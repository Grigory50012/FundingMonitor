import { useRef, useState } from "react";

export type TooltipPosition = { left: number; top: number; below: boolean };

/** Tooltip anchored to an element: above it, or below when there is no room. */
export function useAnchoredTooltip<T extends HTMLElement>() {
  const ref = useRef<T>(null);
  const [position, setPosition] = useState<TooltipPosition | null>(null);
  const show = () => {
    const rect = ref.current?.getBoundingClientRect();
    if (!rect) return;
    const below = rect.top < 100;
    setPosition({
      left: Math.max(8, Math.min(rect.left, window.innerWidth - 288)),
      top: below ? rect.bottom + 8 : rect.top - 8,
      below,
    });
  };
  return { ref, position, show, hide: () => setPosition(null) };
}
