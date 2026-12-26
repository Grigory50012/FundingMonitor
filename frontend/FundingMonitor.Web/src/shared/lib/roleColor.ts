/** Short is red and Long is green everywhere but the chart lines. */
export const roleColor = (role: "Short" | "Long") => role === "Short" ? "var(--tg-negative)" : "var(--tg-positive)";
