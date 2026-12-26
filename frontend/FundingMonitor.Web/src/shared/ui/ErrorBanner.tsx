/** Page-level error above the panels. */
export function ErrorBanner({ message }: { message: string }) {
  return (
    <div
      role="alert"
      className="mb-1.5 p-3 rounded-lg"
      style={{
        backgroundColor: "rgba(229, 57, 53, 0.15)",
        border: "1px solid rgba(229, 57, 53, 0.3)",
        color: "var(--tg-negative)",
      }}
    >
      {message}
    </div>
  );
}
