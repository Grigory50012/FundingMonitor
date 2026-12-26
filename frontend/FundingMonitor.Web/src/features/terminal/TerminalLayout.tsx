import type { ReactNode } from "react";
import { Panel } from "../../shared/ui/Panel";

/** Side panel of a terminal («входа» or «выхода»); collapsed, only its name on a narrow strip. */
export function TerminalShell({ name, open, onOpenChange, children }: {
  name: "входа" | "выхода"; open: boolean; onOpenChange: (open: boolean) => void; children: ReactNode;
}) {
  const label = `${open ? "Свернуть" : "Открыть"} терминал ${name}`;
  const button = (
    <button type="button" className="icon-button" onClick={() => onOpenChange(!open)} title={label} aria-label={label}>{open ? "›" : "‹"}</button>
  );
  if (!open) {
    return (
      <Panel className="flex w-9 shrink-0 flex-col items-center py-2">
        {button}
        <span className="mt-3 panel-text text-[var(--tg-text-secondary)] [writing-mode:vertical-rl]">Терминал {name}</span>
      </Panel>
    );
  }
  return (
    <Panel className="flex w-[320px] shrink-0 flex-col overflow-y-auto! p-3 panel-text">
      <div className="mb-1.5 flex items-center justify-between">
        <h2 className="panel-title">Терминал {name}</h2>
        {button}
      </div>
      {children}
    </Panel>
  );
}

export function Row({ label, title, children }: { label: ReactNode; title?: string; children: ReactNode }) {
  return (
    <div className="flex items-baseline justify-between gap-3 py-px" title={title}>
      <span className="text-[var(--tg-text-secondary)]">{label}</span>
      <span className="text-right tabular-nums">{children}</span>
    </div>
  );
}

/**
 * A titled group of the terminal: the title sits in the dividing line to save height.
 * With `onToggle` the title collapses the group down to that line.
 */
export function Section({ title, first, open = true, onToggle, hint, children }: {
  title: string; first?: boolean; open?: boolean; onToggle?: () => void; hint?: string; children: ReactNode;
}) {
  const heading = "text-[11px] font-semibold text-[var(--tg-text-secondary)]";
  return (
    <section className={first ? "" : "mt-2"}>
      <div className={`${open ? "mb-1" : ""} flex items-center gap-2`}>
        {onToggle ? (
          <h3 className={heading}>
            <button type="button" className="hover:text-[var(--tg-text)]" title={hint} aria-expanded={open} onClick={onToggle}>
              {title} {open ? "▴" : "▾"}
            </button>
          </h3>
        ) : <h3 className={heading}>{title}</h3>}
        <span className="h-px flex-1 bg-[var(--tg-border)]" />
      </div>
      {open && children}
    </section>
  );
}
