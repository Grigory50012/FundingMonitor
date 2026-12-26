import { Component, type ReactNode } from "react";

/** A failure while drawing the page shows a message instead of a blank screen; React logs the error to the console. */
export class ErrorBoundary extends Component<{ children: ReactNode }, { failed: boolean }> {
  state = { failed: false };

  static getDerivedStateFromError() {
    return { failed: true };
  }

  render() {
    if (!this.state.failed) return this.props.children;
    return (
      <main role="alert" className="flex min-h-screen flex-col items-center justify-center gap-3 p-6 text-center text-[var(--tg-text)]"
        style={{ backgroundColor: "var(--tg-bg)" }}>
        <h1 className="panel-title">Страница сломалась</h1>
        <p className="panel-text text-[var(--tg-text-secondary)]">Ошибка при отображении. Сохранённые позиции и настройки не пострадали.</p>
        <div className="flex gap-1.5">
          <button type="button" className="dashboard-control" onClick={() => window.location.reload()}>Обновить страницу</button>
          <button type="button" className="dashboard-control font-normal" onClick={() => window.location.assign("/")}>На главную</button>
        </div>
      </main>
    );
  }
}
