/** Calls `refresh` every `intervalMs` while the tab is visible, and at once when it becomes visible or online. */
export function startDashboardRefresh(refresh: () => void, intervalMs = 5_000): () => void {
  const refreshVisible = () => {
    if (document.visibilityState === "visible") refresh();
  };
  const interval = globalThis.setInterval(refreshVisible, intervalMs);
  document.addEventListener("visibilitychange", refreshVisible);
  window.addEventListener("online", refreshVisible);

  return () => {
    globalThis.clearInterval(interval);
    document.removeEventListener("visibilitychange", refreshVisible);
    window.removeEventListener("online", refreshVisible);
  };
}
