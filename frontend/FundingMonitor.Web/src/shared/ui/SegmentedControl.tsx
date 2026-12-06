import type { KeyboardEvent, ReactNode } from "react";

export type SegmentedOption<T extends string> = { value: T; label: ReactNode; title?: string };

type Props<T extends string> = {
  options: readonly SegmentedOption<T>[];
  value: T;
  onChange: (value: T) => void;
  ariaLabel: string;
  /** Render as tabs that control a panel: ids are `${idPrefix}-${value}`. */
  tabs?: { idPrefix: string; controls: string };
};

/**
 * The one switch of the app: view, period and tab toggles all look and behave
 * the same (track with a raised selected segment, see `.segmented` in index.css).
 */
export function SegmentedControl<T extends string>({ options, value, onChange, ariaLabel, tabs }: Props<T>) {
  const onKeyDown = (event: KeyboardEvent<HTMLButtonElement>) => {
    if (!tabs || !["ArrowLeft", "ArrowRight", "Home", "End"].includes(event.key)) return;
    event.preventDefault();
    const index = options.findIndex((option) => option.value === value);
    const nextIndex = event.key === "Home" ? 0
      : event.key === "End" ? options.length - 1
      : (index + (event.key === "ArrowRight" ? 1 : -1) + options.length) % options.length;
    const next = options[nextIndex].value;
    onChange(next);
    document.getElementById(`${tabs.idPrefix}-${next}`)?.focus();
  };

  return (
    <div className="segmented" role={tabs ? "tablist" : "group"} aria-label={ariaLabel}>
      {options.map((option) => {
        const selected = option.value === value;
        return (
          <button
            key={option.value}
            type="button"
            className="segmented-item"
            title={option.title}
            onClick={() => onChange(option.value)}
            onKeyDown={onKeyDown}
            {...(tabs
              ? { role: "tab", id: `${tabs.idPrefix}-${option.value}`, "aria-selected": selected, "aria-controls": tabs.controls, tabIndex: selected ? 0 : -1 }
              : { "aria-pressed": selected })}
          >
            {option.label}
          </button>
        );
      })}
    </div>
  );
}
