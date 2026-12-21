import { Navigate, Route, Routes } from "react-router";
import { DashboardPage } from "./widgets/dashboard/DashboardPage";
import { PairPage } from "./widgets/pair-analysis/PairPage";
import { PositionPage } from "./widgets/positions/PositionPage";
import { PositionsPage } from "./widgets/positions/PositionsPage";
import { STORAGE_KEYS } from "./config/storageKeys";

// The pair used to live here; it is in the address now (ADR 0017).
try {
  localStorage.removeItem(STORAGE_KEYS.legacyMainFilters);
} catch {
  // Storage disabled: nothing to clean.
}

const App = () => (
  <Routes>
    <Route path="/" element={<DashboardPage />} />
    <Route path="/pair/:symbol/:exchangeA/:exchangeB" element={<PairPage />} />
    <Route path="/positions" element={<PositionsPage />} />
    <Route path="/positions/:id" element={<PositionPage />} />
    <Route path="*" element={<Navigate to="/" replace />} />
  </Routes>
);

export default App;
