import { defineConfig } from "@playwright/test";

const PORT = 4300;
// Build and results stay out of the repository and away from `dist` and the dev server on 5173.
const BUILD = "node_modules/.tmp/e2e-build";

/** Main scenarios in a real browser: the production build with every API answer faked (e2e/fakeApi.ts). */
export default defineConfig({
  testDir: "e2e",
  outputDir: "node_modules/.tmp/e2e-results",
  fullyParallel: true,
  reporter: "list",
  timeout: 20_000,
  use: {
    baseURL: `http://127.0.0.1:${PORT}`,
    viewport: { width: 1700, height: 1000 },
    locale: "ru-RU",
    timezoneId: "Europe/Moscow",
    screenshot: "only-on-failure",
  },
  webServer: {
    command: `vite build --outDir ${BUILD} --emptyOutDir --logLevel warn && vite preview --outDir ${BUILD} --host 127.0.0.1 --port ${PORT} --strictPort`,
    url: `http://127.0.0.1:${PORT}`,
    reuseExistingServer: false,
  },
});
