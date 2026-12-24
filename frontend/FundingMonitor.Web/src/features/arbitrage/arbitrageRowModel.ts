import type { FundingArbitrageDto } from "../../types";
import type { components } from "../../types/generated/api";

export type FuturesArbitrageDto = components["schemas"]["FuturesArbitrageDto"];

/** A row of the funding or the futures table: one pair of exchanges for a coin. */
export type ArbitrageRow = FundingArbitrageDto | FuturesArbitrageDto;

/** Funding rows carry rates and payments; futures rows only prices and the pair's APR. */
export function isFundingRow(row: ArbitrageRow): row is FundingArbitrageDto {
  return "fundingRateA" in row;
}

export type Role = "short" | "long" | null;

/** One exchange of a row, whichever of A/B it is. */
export type Leg = {
  exchange: string;
  /** Exchange symbol, e.g. 1000PEPE-USDT, and how many coins it stands for. */
  symbol: string;
  multiplier: number;
  url: string;
  bid: number;
  ask: number;
  role: Role;
  lastSeenOnUtc?: string | null;
  volume24hUsd?: number | null;
  openInterestUsd?: number | null;
  funding: { rate: number; intervalHours: number | null; payments: number; nextFundingTime: string;
    cap?: number | null; floor?: number | null; held?: boolean } | null;
};

export function getLeg(row: ArbitrageRow, leg: "A" | "B"): Leg {
  const exchange = leg === "A" ? row.exchangeA : row.exchangeB;
  const role: Role = row.shortExchange === exchange ? "short" : row.longExchange === exchange ? "long" : null;
  return {
    exchange,
    symbol: leg === "A" ? row.symbolA : row.symbolB,
    multiplier: leg === "A" ? row.multiplierA : row.multiplierB,
    url: leg === "A" ? row.exchangeAUrl : row.exchangeBUrl,
    bid: leg === "A" ? row.bidPriceA : row.bidPriceB,
    ask: leg === "A" ? row.askPriceA : row.askPriceB,
    role,
    lastSeenOnUtc: "lastSeenOnUtcA" in row ? (leg === "A" ? row.lastSeenOnUtcA : row.lastSeenOnUtcB) : null,
    volume24hUsd: leg === "A" ? row.volume24hUsdA : row.volume24hUsdB,
    openInterestUsd: leg === "A" ? row.openInterestUsdA : row.openInterestUsdB,
    funding: isFundingRow(row) ? {
      rate: leg === "A" ? row.fundingRateA : row.fundingRateB,
      intervalHours: leg === "A" ? row.fundingIntervalHoursA : row.fundingIntervalHoursB,
      payments: leg === "A" ? row.paymentsA : row.paymentsB,
      nextFundingTime: leg === "A" ? row.nextFundingTimeA : row.nextFundingTimeB,
      cap: leg === "A" ? row.fundingRateCapA : row.fundingRateCapB,
      floor: leg === "A" ? row.fundingRateFloorA : row.fundingRateFloorB,
      held: leg === "A" ? row.fundingRateHeldA : row.fundingRateHeldB,
    } : null,
  };
}
