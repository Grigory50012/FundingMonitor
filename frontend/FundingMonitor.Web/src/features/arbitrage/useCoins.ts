import { useQuery } from "@tanstack/react-query";
import { coinOf } from "../../entities/coin/model";
import { getArbitrageCoins } from "./api/getArbitrageCoins";

const NO_COINS: string[] = [];
const toCoins = (symbols: string[]) => symbols.map(coinOf).sort();

/** Coins that form a pair now, for the coin fields; asked for again while the server does not answer. */
export function useCoins(enabled = true) {
  const query = useQuery({
    queryKey: ["arbitrage", "coins"],
    queryFn: ({ signal }) => getArbitrageCoins(signal),
    select: toCoins,
    enabled,
    staleTime: 5 * 60_000,
    refetchInterval: ({ state }) => state.data?.length ? false : 30_000,
  });
  return query.data ?? NO_COINS;
}
