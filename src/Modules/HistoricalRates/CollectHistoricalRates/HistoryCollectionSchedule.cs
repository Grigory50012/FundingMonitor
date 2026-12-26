using FundingMonitor.CurrentMarketData.Contracts;
using FundingMonitor.HistoricalRates.Persistence;
using FundingMonitor.SharedKernel;

namespace FundingMonitor.HistoricalRates.CollectHistoricalRates;

/// <summary>What is left to do with a contract after its last payment was asked for together with the others.</summary>
internal enum BulkOutcome
{
    /// <summary>The awaited payment is stored and nothing else is missing.</summary>
    Collected,
    /// <summary>The exchange has not published the payment yet; the contract is retried after a delay.</summary>
    Unpublished,
    /// <summary>The history may have gaps, so its whole window has to be read.</summary>
    NeedsFullRead
}

/// <summary>
/// Decides which contracts need their history read again. State lives in memory and is rebuilt
/// from the stored history on start: a contract is due when the history lacks its latest payment.
/// </summary>
internal sealed class HistoryCollectionSchedule(TimeProvider timeProvider)
{
    /// <summary>Exchanges report payment times with a few milliseconds of jitter.</summary>
    internal static readonly TimeSpan PaymentTimeTolerance = TimeSpan.FromMinutes(1);

    /// <summary>Without a known interval there is no payment to wait for, so the history is refreshed on a timer.</summary>
    internal static readonly TimeSpan UnknownIntervalRefresh = TimeSpan.FromHours(8);

    /// <summary>
    /// How often the whole window of a contract is read even if no payment is missing: it fills a gap nobody
    /// noticed and picks up rates the exchange has changed. After a start every contract is read once.
    /// </summary>
    internal static readonly TimeSpan FullReadInterval = TimeSpan.FromDays(1);

    internal static readonly TimeSpan FirstRetryDelay = TimeSpan.FromMinutes(1);
    internal static readonly TimeSpan MaxRetryDelay = TimeSpan.FromHours(1);
    internal static readonly TimeSpan ExchangePause = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Passes start on a timer and drift by milliseconds; without slack a delay could end just
    /// after a pass starts and wait for the next one.
    /// </summary>
    private static readonly TimeSpan PassSlack = TimeSpan.FromSeconds(5);

    private readonly Lock _gate = new();
    private readonly Dictionary<(ExchangeId Exchange, Symbol Symbol), ContractState> _contracts = [];
    private readonly Dictionary<ExchangeId, DateTimeOffset> _pausedUntil = [];

    public void Seed(IEnumerable<LatestPayment> latestPayments)
    {
        lock (_gate)
        {
            foreach (var payment in latestPayments)
                GetState(payment.Exchange, payment.Symbol).LastPayment = payment.FundingTime;
        }
    }

    public IReadOnlyList<CurrentMarketDataView> SelectDue(
        ExchangeId exchange,
        IEnumerable<CurrentMarketDataView> contracts)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (_pausedUntil.TryGetValue(exchange, out var pausedUntil) && pausedUntil > now)
                return [];
            return contracts
                .Where(contract => contract.Exchange == exchange && IsDue(contract, now))
                .ToArray();
        }
    }

    /// <summary>
    /// Records a successful read. Returns false when the exchange has not published the awaited
    /// payment yet; the contract is then retried with a growing delay.
    /// </summary>
    public bool RecordSuccess(CurrentMarketDataView contract, DateTimeOffset? latestPayment)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            var state = GetState(contract.Exchange, contract.Symbol);
            if (latestPayment > state.LastPayment || state.LastPayment is null)
                state.LastPayment = latestPayment;
            state.LastAttempt = now;
            state.LastFullRead = now;
            if (IsBehind(contract, state) != true)
            {
                state.Failures = 0;
                state.RetryAt = null;
                return true;
            }

            Delay(contract, state, now);
            return false;
        }
    }

    /// <summary>
    /// Records the answer of a request for the last payments of all contracts; <paramref name="latestPayment"/>
    /// is null when the contract was not in it. A contract that needs a full read stays due.
    /// </summary>
    public BulkOutcome RecordBulk(CurrentMarketDataView contract, DateTimeOffset? latestPayment)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            var state = GetState(contract.Exchange, contract.Symbol);
            if (ExpectedPayment(contract) is not { } expected ||
                !(now - state.LastFullRead < FullReadInterval) ||
                !(state.LastPayment >= expected.AddHours(-contract.FundingIntervalHours!.Value) - PaymentTimeTolerance))
                return BulkOutcome.NeedsFullRead;

            state.LastAttempt = now;
            if (latestPayment > state.LastPayment)
                state.LastPayment = latestPayment;
            if (IsBehind(contract, state) == true)
            {
                Delay(contract, state, now);
                return BulkOutcome.Unpublished;
            }

            state.Failures = 0;
            state.RetryAt = null;
            return BulkOutcome.Collected;
        }
    }

    /// <summary>Records a failed read and returns how long the contract waits before the next one.</summary>
    public TimeSpan RecordFailure(CurrentMarketDataView contract)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            var state = GetState(contract.Exchange, contract.Symbol);
            state.LastAttempt = now;
            return Delay(contract, state, now);
        }
    }

    public DateTimeOffset PauseExchange(ExchangeId exchange)
    {
        var until = timeProvider.GetUtcNow() + ExchangePause;
        lock (_gate)
            _pausedUntil[exchange] = until;
        return until;
    }

    private bool IsDue(CurrentMarketDataView contract, DateTimeOffset now)
    {
        var state = GetState(contract.Exchange, contract.Symbol);
        // A delay belongs to the payment it waited for: the next payment is collected at once.
        if (state.RetryAt > now + PassSlack && state.RetryFor == ExpectedPayment(contract))
            return false;
        // Without a known interval a failed read is retried after its delay; a successful one waits for the refresh.
        return IsBehind(contract, state)
               ?? (state.RetryAt is not null ||
                   state.LastAttempt is not { } lastAttempt || now - lastAttempt >= UnknownIntervalRefresh);
    }

    /// <summary>Null when the contract has no known interval, so there is no payment to compare with.</summary>
    private static bool? IsBehind(CurrentMarketDataView contract, ContractState state) =>
        ExpectedPayment(contract) is { } expected
            ? state.LastPayment is not { } last || last < expected - PaymentTimeTolerance
            : null;

    /// <summary>The payment that has already happened: one interval before the next one.</summary>
    internal static DateTimeOffset? ExpectedPayment(CurrentMarketDataView contract) =>
        contract is { NextFundingTime: { } next, FundingIntervalHours: { } hours } && hours > 0
            ? next.AddHours(-hours)
            : null;

    private static TimeSpan Delay(CurrentMarketDataView contract, ContractState state, DateTimeOffset now)
    {
        // Waiting for a new payment starts over from the first delay.
        var awaited = ExpectedPayment(contract);
        if (state.RetryFor != awaited)
            state.Failures = 0;
        var delay = TimeSpan.FromTicks(Math.Min(
            FirstRetryDelay.Ticks << Math.Min(state.Failures, 16),
            MaxRetryDelay.Ticks));
        state.Failures++;
        state.RetryAt = now + delay;
        state.RetryFor = awaited;
        return delay;
    }

    private ContractState GetState(ExchangeId exchange, Symbol symbol)
    {
        if (!_contracts.TryGetValue((exchange, symbol), out var state))
            _contracts[(exchange, symbol)] = state = new ContractState();
        return state;
    }

    private sealed class ContractState
    {
        public DateTimeOffset? LastPayment { get; set; }
        public DateTimeOffset? LastAttempt { get; set; }
        public DateTimeOffset? LastFullRead { get; set; }
        public int Failures { get; set; }
        public DateTimeOffset? RetryAt { get; set; }
        public DateTimeOffset? RetryFor { get; set; }
    }
}
