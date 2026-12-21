import { useSyncExternalStore } from "react";

/**
 * A value in `localStorage` shared by every component that reads it: a change made in one
 * place re-renders the others at once, and other browser tabs follow through the `storage` event.
 * `parse` turns the saved text (or null) into a valid value.
 */
export function createStoredValue<T>(key: string, parse: (raw: string | null) => T) {
  const listeners = new Set<() => void>();
  const read = () => {
    try {
      return parse(localStorage.getItem(key));
    } catch {
      return parse(null);
    }
  };
  let current = read();
  const notify = () => listeners.forEach((listener) => listener());
  let listening = false;

  function subscribe(listener: () => void) {
    if (!listening) {
      listening = true;
      window.addEventListener("storage", (event) => {
        if (event.key !== key) return;
        current = read();
        notify();
      });
    }
    listeners.add(listener);
    return () => { listeners.delete(listener); };
  }

  function set(value: T) {
    current = value;
    try {
      localStorage.setItem(key, JSON.stringify(value));
    } catch {
      // storage disabled: the value lasts until reload
    }
    notify();
  }

  return {
    get: () => current,
    set,
    use: (): T => useSyncExternalStore(subscribe, () => current),
  };
}
