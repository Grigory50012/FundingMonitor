import { useNavigate } from "react-router";
import { SegmentedControl } from "../../shared/ui/SegmentedControl";

export type MainView = "arbitrage" | "positions";

/** The two views of the main page (ADR 0017): finding a pair and the positions already held. */
export function MainSwitch({ value }: { value: MainView }) {
  const navigate = useNavigate();
  return (
    <SegmentedControl
      ariaLabel="Раздел"
      value={value}
      onChange={(view) => navigate(view === "positions" ? "/positions" : "/")}
      options={[
        { value: "arbitrage", label: "Найти арбитраж", title: "Таблица арбитражных возможностей" },
        { value: "positions", label: "Мои позиции", title: "Открытые позиции и их P&L" },
      ]}
    />
  );
}
