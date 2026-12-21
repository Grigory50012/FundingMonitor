import { useCallback, useRef, useState, type ReactNode } from "react";
import { useDismiss } from "../hooks/useDismiss";

export type SelectMenuOption<T extends string> = { value: T; label: ReactNode; title?: string };

/**
 * One value from a list, as a compact `.dashboard-control` button with a dropdown (`.popover`):
 * for choices whose segments would take too much room in a row. `active` marks a set filter in the
 * accent; a setting that always has a value stays neutral.
 */
export function SelectMenu<T extends string>({ options, value, onChange, ariaLabel, label, title, active = false, align = "left" }: {
  options: readonly SelectMenuOption<T>[];
  value: T;
  onChange: (value: T) => void;
  ariaLabel: string;
  /** Button text; the selected option's label by default. */
  label?: ReactNode;
  title?: string;
  active?: boolean;
  /** Edge the dropdown lines up with: right for controls at the right edge of the screen. */
  align?: "left" | "right";
}) {
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);
  const close = useCallback(() => setOpen(false), []);
  useDismiss(ref, open, close);
  const selected = options.find((option) => option.value === value);

  return (
    <div className="relative" ref={ref}>
      <button type="button" className="dashboard-control" data-active={active} aria-haspopup="listbox" aria-expanded={open}
        aria-label={ariaLabel} title={title} onClick={() => setOpen(!open)}>
        <span className="whitespace-nowrap">{label ?? selected?.label}</span>
        <svg className={`size-3 shrink-0 opacity-60 transition-transform ${open ? "rotate-180" : ""}`} viewBox="0 0 24 24" fill="none"
          stroke="currentColor" strokeWidth={2.6} aria-hidden="true">
          <path strokeLinecap="round" strokeLinejoin="round" d="m6 9 6 6 6-6" />
        </svg>
      </button>

      {open && (
        <div role="listbox" aria-label={ariaLabel} className={`popover min-w-full ${align === "right" ? "left-auto right-0" : ""}`}>
          {options.map((option) => (
            <button key={option.value} type="button" role="option" aria-selected={option.value === value}
              className="popover-item whitespace-nowrap" title={option.title}
              onClick={() => { onChange(option.value); setOpen(false); }}>
              {option.label}
              {option.value === value && (
                <svg className="size-3.5 shrink-0 ml-auto text-[var(--accent)]" viewBox="0 0 24 24" fill="none" stroke="currentColor"
                  strokeWidth={2.6} aria-hidden="true">
                  <path strokeLinecap="round" strokeLinejoin="round" d="m5 12.5 4.5 4.5L19 7.5" />
                </svg>
              )}
            </button>
          ))}
        </div>
      )}
    </div>
  );
}
