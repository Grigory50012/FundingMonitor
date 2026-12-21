import { useSyncExternalStore } from "react";
import { STORAGE_KEYS } from "../../config/storageKeys";
import { parseRefreshInterval, type RefreshIntervalMs } from "./refreshIntervalModel";

// One value for every page and component: changing it in the dashboard header retimes
// whatever else is polling, and other tabs follow through the `storage` event.
const listeners = new Set<() => void>();

function read(): RefreshIntervalMs {
  try {
    return parseRefreshInterval(localStorage.getItem(STORAGE_KEYS.refreshInterval));
  } catch {
    return parseRefreshInterval(null);
  }
}

let current = read();

function subscribe(listener: () => void) {
  listeners.add(listener);
  const onStorage = (event: StorageEvent) => {
    if (event.key !== STORAGE_KEYS.refreshInterval) return;
    current = read();
    listener();
  };
  window.addEventListener("storage", onStorage);
  return () => {
    listeners.delete(listener);
    window.removeEventListener("storage", onStorage);
  };
}

export function setRefreshInterval(value: RefreshIntervalMs) {
  current = value;
  try {
    localStorage.setItem(STORAGE_KEYS.refreshInterval, JSON.stringify(value));
  } catch {
    // storage disabled: the choice lasts until reload
  }
  listeners.forEach((listener) => listener());
}

/** Auto-refresh interval chosen by the user, in milliseconds. */
export function useRefreshInterval(): RefreshIntervalMs {
  return useSyncExternalStore(subscribe, () => current);
}
