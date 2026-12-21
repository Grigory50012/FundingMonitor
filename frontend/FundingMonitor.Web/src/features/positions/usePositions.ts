import { useCallback, useRef } from "react";
import { useMutation, useQueries, useQuery, useQueryClient } from "@tanstack/react-query";
import { getApiErrorMessage } from "../../shared/api/apiErrorModel";
import { arbitrageRefreshOptions } from "../arbitrage/arbitrageRefreshOptions";
import { useRefreshInterval } from "../refresh/useRefreshInterval";
import { getArbitrageCoins } from "../arbitrage/api/getArbitrageCoins";
import {
  closePosition, createPosition, deletePosition, getFundingPair, getPosition, getPositions, updatePosition, type PairSides,
} from "./api/positionsApi";
import type { PositionDto, SavePositionRequest } from "./positionsModel";

const POSITIONS_KEY = ["positions"] as const;

const sidesOf = (position: PositionDto): PairSides => ({
  symbol: position.symbol,
  shortExchange: position.shortExchange,
  longExchange: position.longExchange,
  shortSymbol: position.shortSymbol,
  longSymbol: position.longSymbol,
});

export const pairKey = (sides: PairSides) =>
  ["arbitrage", "pair", sides.symbol, sides.shortExchange, sides.longExchange, sides.shortSymbol ?? "", sides.longSymbol ?? ""] as const;

export function useOpenPositions() {
  const query = useQuery({
    queryKey: [...POSITIONS_KEY, "open"],
    queryFn: ({ signal }) => getPositions("open", signal),
    staleTime: 30_000,
  });
  return {
    positions: query.data ?? [],
    isLoading: query.isLoading,
    error: query.error ? getApiErrorMessage(query.error, "Не удалось загрузить позиции") : null,
  };
}

export function usePosition(id: string | undefined) {
  const query = useQuery({
    queryKey: [...POSITIONS_KEY, "one", id],
    queryFn: ({ signal }) => getPosition(id!, signal),
    enabled: Boolean(id),
    staleTime: 30_000,
  });
  return {
    position: query.data ?? undefined,
    missing: query.data === null,
    isLoading: query.isLoading,
    error: query.error ? getApiErrorMessage(query.error, "Не удалось загрузить позицию") : null,
  };
}

/** Rows of the pairs of the positions with their sides; the page calls `refresh` on its schedule. */
export function usePositionRows(positions: readonly PositionDto[]) {
  const intervalMs = useRefreshInterval();
  const queries = useQueries({
    queries: positions.map((position) => ({
      queryKey: pairKey(sidesOf(position)),
      queryFn: ({ signal }: { signal: AbortSignal }) => getFundingPair(sidesOf(position), signal),
      ...arbitrageRefreshOptions(true, intervalMs),
    })),
  });
  // The latest queries, so that one stable `refresh` serves the page's timer.
  const latest = useRef(queries);
  latest.current = queries;
  const refresh = useCallback(() => {
    for (const query of latest.current) void query.refetch({ cancelRefetch: false });
  }, []);
  const updatedAt = Math.min(...queries.map((query) => query.dataUpdatedAt || Infinity));
  return {
    rows: Object.fromEntries(positions.map((position, index) => [position.id, queries[index]?.data ?? undefined])),
    loading: queries.some((query) => query.isLoading),
    updatedAt: Number.isFinite(updatedAt) ? updatedAt : 0,
    error: queries.find((query) => query.error)?.error,
    refresh,
  };
}

/** The pair row for a form: the exchange symbols of the legs and the prices to start from. */
export function usePairSides(sides: PairSides | null) {
  const query = useQuery({
    queryKey: sides ? pairKey(sides) : ["arbitrage", "pair", "none"],
    queryFn: ({ signal }) => getFundingPair(sides!, signal),
    enabled: sides != null,
    staleTime: 5_000,
  });
  return { row: query.data ?? undefined, notQuoted: query.data === null, isLoading: sides != null && query.isLoading };
}

/** Saving, closing and deleting refresh the lists and the position. */
export function usePositionMutations() {
  const client = useQueryClient();
  const invalidate = () => client.invalidateQueries({ queryKey: POSITIONS_KEY });
  const save = useMutation({
    mutationFn: ({ id, request }: { id?: string; request: SavePositionRequest }) =>
      id ? updatePosition(id, request) : createPosition(request),
    onSuccess: invalidate,
  });
  const close = useMutation({ mutationFn: closePosition, onSuccess: invalidate });
  const remove = useMutation({ mutationFn: deletePosition, onSuccess: invalidate });
  const failed = save.error ?? close.error ?? remove.error;
  return {
    save, close, remove,
    error: failed ? getApiErrorMessage(failed, "Не удалось сохранить позицию") : null,
  };
}

/** Coins that form a pair now, for the coin field of the form. */
export function useCoins(enabled: boolean) {
  const query = useQuery({
    queryKey: ["arbitrage", "coins"],
    queryFn: ({ signal }) => getArbitrageCoins(signal),
    enabled,
    staleTime: 5 * 60_000,
  });
  return query.data ?? [];
}
