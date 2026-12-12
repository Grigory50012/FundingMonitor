// sessionStorage keeps state until the browser tab is closed. It may be disabled:
// then reads return null and writes are dropped, and the page works without it.

export function readSession(key: string): string | null {
  try {
    return sessionStorage.getItem(key);
  } catch {
    return null;
  }
}

export function writeSession(key: string, value: string) {
  try {
    sessionStorage.setItem(key, value);
  } catch {
    // Storage disabled: the value is just not kept.
  }
}
