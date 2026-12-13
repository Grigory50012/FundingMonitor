import type { ReactNode } from "react";
import { createPortal } from "react-dom";
import type { TooltipPosition } from "../hooks/useAnchoredTooltip";

export function AnchoredTooltip({ id, position, children }: { id: string; position: TooltipPosition | null; children: ReactNode }) {
  if (!position) return null;
  return createPortal(
    <span
      id={id}
      role="tooltip"
      className="pointer-events-none fixed z-[1000] w-max max-w-[min(280px,calc(100vw-16px))] rounded border border-[var(--tg-border)] bg-[var(--tg-bg-secondary)] px-2 py-1 text-xs text-[var(--tg-text)] shadow-lg [overflow-wrap:anywhere]"
      style={{ left: position.left, top: position.top, transform: position.below ? undefined : "translateY(-100%)" }}
    >
      {children}
    </span>,
    document.body,
  );
}
