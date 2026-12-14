import { useId, useState, type ReactNode } from "react";
import { AnchoredTooltip } from "./AnchoredTooltip";
import { useAnchoredTooltip } from "../hooks/useAnchoredTooltip";

/** Copies `text` on click; the tooltip offers the copy and then reports it. */
export function CopyText({ text, className, style, children }: {
  text: string;
  className?: string;
  style?: React.CSSProperties;
  children: ReactNode;
}) {
  const tooltipId = useId();
  const tooltip = useAnchoredTooltip<HTMLButtonElement>();
  const [message, setMessage] = useState("");
  const hide = () => { tooltip.hide(); setMessage(""); };

  return (
    <>
      <button
        ref={tooltip.ref}
        type="button"
        className={`cursor-copy rounded-sm text-inherit focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-[var(--accent)] ${className ?? ""}`}
        style={style}
        aria-label={`Скопировать ${text}`}
        aria-describedby={tooltip.position ? tooltipId : undefined}
        onMouseEnter={tooltip.show}
        onMouseLeave={hide}
        onFocus={tooltip.show}
        onBlur={hide}
        onKeyDown={(event) => { if (event.key === "Escape") hide(); }}
        onClick={async (event) => {
          // The row around it opens the pair.
          event.stopPropagation();
          tooltip.show();
          try {
            await navigator.clipboard.writeText(text);
            setMessage("Скопировано");
          } catch {
            setMessage("Не удалось скопировать");
          }
        }}
      >
        {children}
      </button>
      <span className="sr-only" role="status">{message}</span>
      <AnchoredTooltip id={tooltipId} position={tooltip.position}>
        {message || `Скопировать ${text}`}
      </AnchoredTooltip>
    </>
  );
}
