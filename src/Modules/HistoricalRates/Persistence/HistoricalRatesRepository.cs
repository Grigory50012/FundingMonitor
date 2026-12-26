using FundingMonitor.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace FundingMonitor.HistoricalRates.Persistence;

internal sealed class HistoricalRatesRepository(
    HistoricalRatesDbContext dbContext,
    HistoryVersion version) : IHistoricalRatesRepository
{
    /// <summary>
    /// Inserts new payments and updates a stored one only when the exchange changed its rate or type:
    /// every collection re-reads the whole history window, and rewriting unchanged rows would
    /// turn each of them into a dead tuple for VACUUM.
    /// </summary>
    public async Task StoreHistoryAsync(
        IReadOnlyCollection<HistoricalFundingRate> rates,
        CancellationToken cancellationToken)
    {
        if (rates.Count == 0)
            return;

        const string sql = """
            INSERT INTO historical_rates."HistoricalFundingRates"
                ("Exchange", "NormalizedSymbol", "FundingRate", "FundingTime", "CollectedOnUtc", "IsSpecial")
            SELECT *
            FROM unnest(
                @exchanges::text[],
                @symbols::text[],
                @funding_rates::numeric[],
                @funding_times::timestamptz[],
                @collected_on_utc::timestamptz[],
                @is_special::boolean[])
            ON CONFLICT ("Exchange", "NormalizedSymbol", "FundingTime")
            DO UPDATE SET
                "FundingRate" = EXCLUDED."FundingRate",
                "CollectedOnUtc" = EXCLUDED."CollectedOnUtc",
                "IsSpecial" = EXCLUDED."IsSpecial"
            WHERE "HistoricalFundingRates"."FundingRate" <> EXCLUDED."FundingRate"
               OR "HistoricalFundingRates"."IsSpecial" <> EXCLUDED."IsSpecial";
            """;
        var values = rates.ToArray();
        object[] parameters =
        [
            new NpgsqlParameter<string[]>("exchanges", values.Select(rate => rate.Exchange.Value).ToArray())
            {
                NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.Text
            },
            new NpgsqlParameter<string[]>("symbols", values.Select(rate => rate.Symbol.Value).ToArray())
            {
                NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.Text
            },
            new NpgsqlParameter<decimal[]>("funding_rates", values.Select(rate => rate.FundingRate).ToArray())
            {
                NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.Numeric
            },
            new NpgsqlParameter<DateTimeOffset[]>("funding_times", values.Select(rate => rate.FundingTime).ToArray())
            {
                NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.TimestampTz
            },
            new NpgsqlParameter<DateTimeOffset[]>("collected_on_utc", values.Select(rate => rate.CollectedOnUtc).ToArray())
            {
                NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.TimestampTz
            },
            new NpgsqlParameter<bool[]>("is_special", values.Select(rate => rate.IsSpecial).ToArray())
            {
                NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.Boolean
            }
        ];
        int? changedRows = null;
        try
        {
            changedRows = await dbContext.Database.ExecuteSqlRawAsync(sql, parameters, cancellationToken);
        }
        finally
        {
            // After a failure the rows may still have been committed, so it counts as a change.
            if (changedRows != 0)
                version.Advance();
        }
    }

    public async Task<IReadOnlyList<LatestPayment>> GetLatestPaymentsAsync(CancellationToken cancellationToken)
    {
        var rows = await dbContext.HistoricalFundingRates.AsNoTracking()
            .GroupBy(item => new { item.Exchange, item.NormalizedSymbol })
            .Select(group => new { group.Key.Exchange, group.Key.NormalizedSymbol, FundingTime = group.Max(item => item.FundingTime) })
            .ToListAsync(cancellationToken);
        return rows.Select(item => new LatestPayment(
            ExchangeId.Parse(item.Exchange),
            Symbol.Create(item.NormalizedSymbol),
            item.FundingTime)).ToArray();
    }

    public async Task<IReadOnlyList<HistoricalFundingRate>> GetPaymentsAsync(
        PaymentsQuery query,
        CancellationToken cancellationToken)
    {
        var databaseQuery = dbContext.HistoricalFundingRates.AsNoTracking();
        if (query.Symbol is { } symbol)
            databaseQuery = databaseQuery.Where(item => item.NormalizedSymbol == symbol.Value);
        if (query.Exchanges is { Count: > 0 })
        {
            var exchanges = query.Exchanges.Select(item => item.Value).ToArray();
            databaseQuery = databaseQuery.Where(item => exchanges.Contains(item.Exchange));
        }
        if (query.From is { } from)
            databaseQuery = databaseQuery.Where(item => item.FundingTime >= from);
        if (query.Until is { } until)
            databaseQuery = databaseQuery.Where(item => item.FundingTime <= until);

        // No row limit: retention bounds the table (90 days of hourly payments is 2160 rows per contract).
        var rows = await databaseQuery
            .Select(item => new { item.Exchange, item.NormalizedSymbol, item.FundingRate, item.FundingTime, item.CollectedOnUtc, item.IsSpecial })
            .ToListAsync(cancellationToken);
        return rows.Select(item => new HistoricalFundingRate(
            ExchangeId.Parse(item.Exchange),
            Symbol.Create(item.NormalizedSymbol),
            item.FundingRate,
            item.FundingTime,
            item.CollectedOnUtc,
            item.IsSpecial)).ToArray();
    }
}
