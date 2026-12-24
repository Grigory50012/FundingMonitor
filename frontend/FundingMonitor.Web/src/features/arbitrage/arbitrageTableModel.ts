const SWAPPED_FIELDS = [
  "exchange", "exchangeUrl", "symbol", "multiplier", "bidPrice", "askPrice", "fundingRate", "apr",
  "fundingIntervalHours", "payments", "nextFundingTime", "lastSeenOnUtc",
  "volume24hUsd", "openInterestUsd", "fundingRateCap", "fundingRateFloor", "delistingOnUtc", "fundingRateHeld",
] as const;

function legKey(field: (typeof SWAPPED_FIELDS)[number], leg: "A" | "B") {
  return field === "exchangeUrl" ? `exchange${leg}Url` : `${field}${leg}`;
}

/** Returns the row with the short leg as A, so every pair reads Short then Long (as in the history panel). */
export function orientShortFirst<T extends { exchangeA: string; exchangeB: string; shortExchange: string }>(row: T): T {
  if (row.shortExchange !== row.exchangeB) return row;
  const result: Record<string, unknown> = { ...row };
  const source = row as Record<string, unknown>;
  for (const field of SWAPPED_FIELDS) {
    const a = legKey(field, "A");
    const b = legKey(field, "B");
    if (!(a in source) || !(b in source)) continue;
    result[a] = source[b];
    result[b] = source[a];
  }
  return result as T;
}

/** Funding earned by the pair per day, percent of position size. */
export function dailyFundingPercent(aprSpread: number | null) {
  return aprSpread == null ? null : aprSpread / 365;
}

/**
 * Effect of a funding rate on the position: positive when the position
 * receives it (short with a positive rate, long with a negative one).
 */
export function fundingEffect(rate: number, role: "short" | "long" | null) {
  if (role == null) return null;
  return role === "short" ? rate : -rate;
}

export const calcFundingRate = (rate: number): number => rate * 100;

/** "33м", "2ч 5м", "4ч"; "сейчас" once the time has come. */
export function formatTimeUntil(ms: number) {
  if (ms <= 0) return "сейчас";
  const minutes = Math.ceil(ms / 60_000);
  if (minutes < 60) return `${minutes}м`;
  const rest = minutes % 60;
  return rest ? `${Math.floor(minutes / 60)}ч ${rest}м` : `${minutes / 60}ч`;
}

type FundingLeg = { exchange: string; rate: number; payments: number; apr: number };

/**
 * Where the pair's APR comes from: the short leg receives its APR, the long leg
 * pays its APR, so the total is aprShort − aprLong (rates as fractions, APR in percent).
 */
export function aprBreakdown(short: FundingLeg, long: FundingLeg) {
  const shortEffect = short.apr;
  const longEffect = -long.apr;
  return {
    short: { ...short, effect: shortEffect, receives: shortEffect >= 0 },
    long: { ...long, effect: longEffect, receives: longEffect >= 0 },
    total: shortEffect + longEffect,
    daily: (shortEffect + longEffect) / 365,
  };
}

/** Quotes arrive every few seconds; after this long without an update a leg's spread is not trusted. */
export const STALE_AFTER_MS = 30_000;

/**
 * Age of a leg's data in milliseconds when it is stale, otherwise null
 * (also null when the time is unknown, so old API responses show no warning).
 */
export function staleAge(lastSeenOnUtc: string | null | undefined, now: number, staleAfterMs = STALE_AFTER_MS) {
  const seen = lastSeenOnUtc ? Date.parse(lastSeenOnUtc) : NaN;
  if (!Number.isFinite(seen)) return null;
  const age = now - seen;
  return age > staleAfterMs ? age : null;
}

/** "45 с", "3 мин", "2 ч". */
export function formatAge(ms: number) {
  const seconds = Math.floor(ms / 1000);
  if (seconds < 60) return `${seconds} с`;
  const minutes = Math.floor(seconds / 60);
  return minutes < 60 ? `${minutes} мин` : `${Math.floor(minutes / 60)} ч`;
}

/** "+1 пара", "+3 пары", "+5 пар". */
export function morePairsLabel(count: number) {
  const tens = count % 100;
  const ones = count % 10;
  const word = tens >= 11 && tens <= 14 ? "пар" : ones === 1 ? "пара" : ones >= 2 && ones <= 4 ? "пары" : "пар";
  return `+${count} ${word}`;
}

/** Offset of the browser's time zone at the given moment: "UTC+3", "UTC−5", "UTC". */
export function zoneLabel(at: Date) {
  const offset = -at.getTimezoneOffset();
  if (offset === 0) return "UTC";
  const hours = Math.floor(Math.abs(offset) / 60);
  const minutes = Math.abs(offset) % 60;
  return `UTC${offset > 0 ? "+" : "−"}${hours}${minutes ? `:${String(minutes).padStart(2, "0")}` : ""}`;
}

/**
 * Quiet mark next to the exchange badge when the exchange names the coin differently: "×1000" when its
 * symbol stands for many coins (1000PEPE, SHIB1000), its own ticker otherwise (PUMPFUN for PUMP).
 * Null when the exchange lists the coin under its common name.
 */
export function legMark(exchange: string, symbol: string, multiplier: number, coin: string) {
  const base = symbol.replace(/-USDT$/, "");
  const coinBase = coin.replace(/-USDT$/, "");
  if (multiplier > 1) {
    const label = multiplier >= 1_000_000 && multiplier % 1_000_000 === 0
      ? `×${multiplier / 1_000_000}M` : `×${multiplier}`;
    return { label, title: `На ${exchange} торгуется как ${base}: цена за ${multiplier.toLocaleString("ru")} ${coinBase}. ` +
      "Спред цены считается за одну монету" };
  }
  if (base === coinBase) return null;
  return { label: base, title: `На ${exchange} торгуется как ${base}` };
}

type PriceRow = {
  symbol: string; symbolA: string; symbolB: string; multiplierA: number; multiplierB: number;
  bidPriceA: number; askPriceA: number; bidPriceB: number; askPriceB: number;
};

/**
 * Prices for choosing the number of decimals: each leg's prices under its exchange symbol
 * (1000PEPE and PEPE differ a thousandfold), and prices of one coin under the coin for the spread.
 */
export function priceSamples(row: PriceRow) {
  const legs = [
    { symbol: row.symbolA, multiplier: row.multiplierA, prices: [row.bidPriceA, row.askPriceA] },
    { symbol: row.symbolB, multiplier: row.multiplierB, prices: [row.bidPriceB, row.askPriceB] },
  ];
  return legs.flatMap(({ symbol, multiplier, prices }) => prices.flatMap((value) => [
    { symbol, value },
    { symbol: row.symbol, value: value / multiplier },
  ]));
}

type PairKey = { symbol: string; shortExchange: string; longExchange: string };
type SelectedPair = { symbol: string; short: string; long: string };

/** Whether the row is the pair open in the history panel (symbol with or without -USDT, any case). */
export function isSelectedPair(row: PairKey, selected: SelectedPair | null | undefined) {
  if (!selected) return false;
  const base = (symbol: string) => symbol.toUpperCase().replace(/-USDT$/, "");
  return base(row.symbol) === base(selected.symbol) &&
    row.shortExchange.toLowerCase() === selected.short.toLowerCase() &&
    row.longExchange.toLowerCase() === selected.long.toLowerCase();
}

export type SignalTone = "good" | "warn" | "bad";
export type PairSignal = { key: string; text: string; tone: SignalTone; title: string };

type SignalRow = {
  priceSpreadPercent: number;
  aprSpread: number;
  fundingRateA: number;
  fundingRateB: number;
  fundingIntervalHoursA: number;
  fundingIntervalHoursB: number;
  spreadApr3d?: number | null;
  positiveStreakDays?: number | null;
  historyDays?: number | null;
  shortExchange: string;
  longExchange: string;
  fundingRateCapA?: number | null;
  fundingRateFloorA?: number | null;
  fundingRateCapB?: number | null;
  fundingRateFloorB?: number | null;
  /** The exchange has no forecast for the new interval yet: the rate is the last one before the payment. */
  fundingRateHeldA?: boolean;
  fundingRateHeldB?: boolean;
} & DelistingRow;

/** Legs of a funding or futures row with the settlement time of an announced delisting, if any. */
type DelistingRow = {
  exchangeA: string;
  exchangeB: string;
  shortExchange: string;
  delistingOnUtcA?: string | null;
  delistingOnUtcB?: string | null;
};

/** "19.12, 12:00" in the given time zone (the browser's by default). */
function formatDateTime(iso: string, timeZone?: string) {
  return new Intl.DateTimeFormat("ru-RU", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit", timeZone })
    .format(new Date(iso));
}

/**
 * "DEL" when an exchange announced the delisting of a leg's contract. Such a pair often looks like
 * the best one (holders close, the price and the rate drift away from other exchanges), but a new
 * position can no longer be opened there. Works for funding and futures rows.
 */
export function delistingSignal(row: DelistingRow, timeZone?: string): PairSignal | null {
  const legs = [
    { exchange: row.exchangeA, time: row.delistingOnUtcA },
    { exchange: row.exchangeB, time: row.delistingOnUtcB },
  ].filter((leg): leg is { exchange: string; time: string } => !!leg.time);
  if (!legs.length) return null;
  const lines = legs.map((leg) =>
    `${leg.exchange === row.shortExchange ? "Short" : "Long"} ${leg.exchange}: делистинг контракта, расчёт ${formatDateTime(leg.time, timeZone)}`);
  return { key: "delist", text: "DEL", tone: "bad", title: [...lines,
    "До расчёта биржа обычно принимает только ордера на закрытие: новую позицию не открыть, а цена и ставка уходят от других бирж"].join("\n") };
}

/** A rate this close to the exchange's limit (share of the limit) counts as at the limit. */
export const AT_LIMIT_SHARE = 0.95;

/** "±2%" or "−1,5%…+2%": the exchange's limits of the rate per payment; null when unknown. */
export function formatRateLimit(cap: number | null | undefined, floor: number | null | undefined) {
  if (cap == null && floor == null) return null;
  const pctOf = (value: number) => `${(Math.abs(value) * 100).toFixed(4).replace(/\.?0+$/, "").replace(".", ",")}%`;
  if (cap != null && floor != null && Math.abs(cap + floor) < 1e-12) return `±${pctOf(cap)}`;
  return `${floor != null ? `−${pctOf(floor)}` : "…"}…${cap != null ? `+${pctOf(cap)}` : "…"}`;
}

/** Whether a rate has reached the limit on its side: the cap when positive, the floor when negative. */
export function atRateLimit(rate: number, cap: number | null | undefined, floor: number | null | undefined) {
  if (rate > 0) return cap != null && rate >= cap * AT_LIMIT_SHARE;
  if (rate < 0) return floor != null && rate <= floor * AT_LIMIT_SHARE;
  return false;
}

/**
 * "MAX" sign when a leg's rate is at the exchange's limit. Green when the leg receives
 * (its income is at the maximum and usually stays there while the market is skewed),
 * red when it pays the maximum. The row must be short-first (A = Short, B = Long).
 */
function rateLimitSignal(row: SignalRow): PairSignal | null {
  const legs = [
    { role: "Short", exchange: row.shortExchange, rate: row.fundingRateA, cap: row.fundingRateCapA, floor: row.fundingRateFloorA, receives: row.fundingRateA > 0 },
    { role: "Long", exchange: row.longExchange, rate: row.fundingRateB, cap: row.fundingRateCapB, floor: row.fundingRateFloorB, receives: row.fundingRateB < 0 },
  ].filter((leg) => atRateLimit(leg.rate, leg.cap, leg.floor));
  if (!legs.length) return null;
  // Both legs at the limit on the same side: the rates are pinned, so the spread shows the limits,
  // not the real imbalance, and it changes only when one rate leaves its limit.
  if (legs.length === 2 && Math.sign(legs[0].rate) === Math.sign(legs[1].rate)) {
    return { key: "limit", text: "MAX", tone: "warn",
      title: `Обе ставки у лимитов бирж (Short ${pct(legs[0].rate * 100, 4)}, лимит ${formatRateLimit(legs[0].cap, legs[0].floor)}; Long ${pct(legs[1].rate * 100, 4)}, лимит ${formatRateLimit(legs[1].cap, legs[1].floor)}): спред APR зажат лимитами и не показывает настоящий перекос рынка. Он изменится, только когда одна из ставок отойдёт от лимита` };
  }
  const lines = legs.map((leg) => `${leg.role} ${leg.exchange}: ставка ${pct(leg.rate * 100, 4)} у лимита биржи ${formatRateLimit(leg.cap, leg.floor)} — ${leg.receives
    ? "нога получает максимум; пока перекос рынка держится, ставка обычно остаётся у лимита, но расти ей некуда"
    : "нога платит максимум; пока перекос рынка держится, ставка обычно остаётся у лимита"}`);
  return { key: "limit", text: "MAX", tone: legs.some((leg) => !leg.receives) ? "bad" : "good", title: lines.join("\n") };
}

/** Every sign has a fixed place, so signs do not jump between rows. */
export const SIGNAL_ORDER = ["intervals", "price", "streak", "delist", "payback", "spike", "limit", "both", "new"] as const;
/** Signs most pairs have: they get fixed slots on the first line, kept empty when absent. */
export const PRIMARY_SIGNALS: readonly string[] = ["intervals", "price", "streak"];
const pct = (value: number, digits = 2) => `${value > 0 ? "+" : ""}${value.toFixed(digits).replace(".", ",")}%`;

/** "1 д 10 ч", "5 ч", "7+ д". */
function formatDays(days: number) {
  if (days >= 7) return "7+ д";
  const hours = Math.floor(days * 24);
  const whole = Math.floor(hours / 24);
  const rest = hours % 24;
  if (!whole) return `${rest} ч`;
  return rest ? `${whole} д ${rest} ч` : `${whole} д`;
}

/**
 * Road-sign style hints about a funding pair, in the fixed SIGNAL_ORDER: what makes it easier
 * or harder to trade. The row must be short-first (A = Short, B = Long).
 */
export function pairSignals(row: SignalRow): PairSignal[] {
  const signals: PairSignal[] = [];
  const { fundingIntervalHoursA: shortHours, fundingIntervalHoursB: longHours } = row;

  signals.push(shortHours === longHours
    ? { key: "intervals", text: "=", tone: "good", title: `Одинаковые интервалы выплат (${shortHours} ч): выплаты приходят одновременно, ноги перекрывают друг друга` }
    : { key: "intervals", text: "≠", tone: "bad", title: `Разные интервалы: Short платит раз в ${shortHours} ч, Long — раз в ${longHours} ч. Между выплатами одна нога не перекрыта другой, сложнее считать и вести. Новичкам лучше избегать` });

  const price = row.priceSpreadPercent;
  if (price > 0) {
    signals.push({ key: "price", text: "▲", tone: "good", title: `Спред цены ${pct(price, 3)}: вход по выгодной цене, разница цен работает на вас` });
  } else if (price < 0) {
    signals.push({ key: "price", text: "▼", tone: "bad", title: `Спред цены ${pct(price, 3)}: на входе теряется часть дохода` });
    const daily = row.aprSpread / 365;
    const paybackDays = daily > 0 ? -price / daily : null;
    if (paybackDays != null && paybackDays > 1) {
      const shown = paybackDays >= 10 ? Math.round(paybackDays).toString() : paybackDays.toFixed(1).replace(".", ",").replace(",0", "");
      signals.push({ key: "payback", text: `◷${shown}д`, tone: "bad",
        title: `Потеря на спреде цены (${pct(price, 3)}) равна ${shown} дн. фандинга при текущих ставках (${pct(daily, 3)} в сутки). Только вход, без выхода и комиссий` });
    }
  }

  const streak = row.positiveStreakDays;
  if (streak != null) {
    const tone: SignalTone = streak >= 3 ? "good" : streak >= 1 ? "warn" : "bad";
    // Under a day the count is in hours, so 18 positive hours do not read as "0 days".
    const hours = Math.floor(streak * 24);
    const text = streak >= 7 ? "7д+" : streak >= 1 ? `${Math.floor(streak)}д` : streak > 0 ? (hours ? `${hours}ч` : "<1ч") : "0д";
    const title = streak > 0
      ? `Спред по прошедшим выплатам держится в плюсе ${formatDays(streak)} подряд`
      : "Спред по последним прошедшим выплатам не в плюсе (ноль или минус): текущий APR пока не подтверждён выплатами";
    signals.push({ key: "streak", text, tone, title });
  }

  const apr = row.aprSpread;
  const past = row.spreadApr3d;
  if (apr != null && past != null && apr > 3 * past && apr - past > 100) {
    signals.push({ key: "spike", text: "ϟ", tone: "bad",
      title: `Всплеск: текущий APR ${pct(apr, 0)} намного выше, чем по выплатам за 3 дня (${pct(past, 0)}). Такие ставки часто быстро сбрасываются` });
  }

  const limit = rateLimitSignal(row);
  if (limit) signals.push(limit);

  if (row.fundingRateA > 0 && row.fundingRateB < 0) {
    signals.push({ key: "both", text: "⇄", tone: "good", title: "Обе ноги получают фандинг: Short при положительной ставке, Long при отрицательной" });
  }

  const delisting = delistingSignal(row);
  if (delisting) signals.push(delisting);

  if (row.historyDays != null && row.historyDays < 3) {
    signals.push({ key: "new", text: "NEW", tone: "bad",
      title: `Истории выплат всего ${formatDays(row.historyDays)}: возможно, новый листинг, статистике рано доверять` });
  }

  return signals.sort((a, b) =>
    SIGNAL_ORDER.indexOf(a.key as (typeof SIGNAL_ORDER)[number]) - SIGNAL_ORDER.indexOf(b.key as (typeof SIGNAL_ORDER)[number]));
}

/** Below this 24h volume a leg is hard to enter and exit without moving the price. */
export const LOW_VOLUME_USD = 1_000_000;
/** Below this even a small position moves the price, and the price spread may not be real. */
export const VERY_LOW_VOLUME_USD = 100_000;

/** "$850K", "$12,3M", "$1,2B"; null as "—". */
export function formatUsdCompact(value: number | null | undefined) {
  if (value == null || !Number.isFinite(value)) return "—";
  const units: [number, string][] = [[1e9, "B"], [1e6, "M"], [1e3, "K"]];
  for (const [size, suffix] of units) {
    // 999 999 rounds up to "$1M", not "$1000K".
    if (value >= size * 0.9995) {
      const scaled = value / size;
      const digits = scaled >= 100 ? 0 : 1;
      return `$${scaled.toFixed(digits).replace(".", ",").replace(/,0$/, "")}${suffix}`;
    }
  }
  return `$${Math.round(value)}`;
}

/**
 * Caption under a leg's price: 24h volume and open interest, as separate parts so only the
 * volume is highlighted: "warn" under LOW_VOLUME_USD, "bad" under VERY_LOW_VOLUME_USD.
 * Null when the exchange gave neither.
 */
export function liquidityCaption(volume24hUsd: number | null | undefined, openInterestUsd: number | null | undefined) {
  if (volume24hUsd == null && openInterestUsd == null) return null;
  return {
    volume: `об. ${formatUsdCompact(volume24hUsd)}`,
    openInterest: openInterestUsd == null ? null : `OI ${formatUsdCompact(openInterestUsd)}`,
    tone: volume24hUsd == null ? null
      : volume24hUsd < VERY_LOW_VOLUME_USD ? "bad" as const
      : volume24hUsd < LOW_VOLUME_USD ? "warn" as const : null,
  };
}
