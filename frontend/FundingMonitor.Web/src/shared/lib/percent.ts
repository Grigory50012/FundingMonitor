/** Non-negative percent typed by the user: "5", "0,5", ".5". Undefined when it is not one. */
export function parsePercent(value: string): number | undefined {
  const trimmed = value.trim();
  if (!/^(\d+([.,]\d*)?|[.,]\d+)$/.test(trimmed)) return undefined;
  const parsed = Number(trimmed.replace(",", "."));
  return Number.isFinite(parsed) ? parsed : undefined;
}
