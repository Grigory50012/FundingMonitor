import { STORAGE_KEYS } from "../../config/storageKeys";
import { createStoredValue } from "../../shared/hooks/storedValue";
import { parseRefreshInterval, type RefreshIntervalMs } from "./refreshIntervalModel";

// One value for every page: changing it in the dashboard header retimes whatever else is polling.
const refreshInterval = createStoredValue(STORAGE_KEYS.refreshInterval, parseRefreshInterval);

export const setRefreshInterval: (value: RefreshIntervalMs) => void = refreshInterval.set;

/** Auto-refresh interval chosen by the user, in milliseconds. */
export const useRefreshInterval: () => RefreshIntervalMs = refreshInterval.use;
