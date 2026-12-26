import { test as base, expect, type Page, type Route } from "@playwright/test";
import { FUNDING_ROWS, FUTURES_ROWS, NOW, fundingRow, history, orderBook, type Position, type SavePosition } from "./marketData";

/**
 * The backend of a test, in memory. No request leaves the browser: an address it does not know fails the
 * test, so a scenario can neither depend on the market nor write to the real database.
 */
export class FakeApi {
  positions: Position[] = [];
  /** Requests that change data, in order: "POST /Positions/…/close". */
  readonly changes: string[] = [];
  readonly saved: SavePosition[] = [];
  readonly unknown: string[] = [];
  /** Queries of the arbitrage table, to see which filters reached the server. */
  readonly fundingQueries: string[] = [];
  private readonly failures = new Set<string>();

  /** The address answers 500 from now on, e.g. "GET /Arbitrage/funding". */
  fail(request: string) {
    this.failures.add(request);
  }

  async install(page: Page) {
    await page.route("**/api/**", (route) => this.answer(route));
  }

  private async answer(route: Route) {
    const request = route.request();
    const url = new URL(request.url());
    const path = url.pathname.replace("/api/v1", "");
    const query = url.searchParams;
    const name = `${request.method()} ${path}`;
    if (request.method() !== "GET") this.changes.push(name);
    if (this.failures.has(name)) return route.fulfill({ status: 500, json: { title: "Internal Server Error" } });

    const position = this.positions.find(({ id }) => path.startsWith(`/Positions/${id}`));
    switch (name) {
      case "GET /Arbitrage/funding": {
        this.fundingQueries.push(url.search);
        const symbol = query.get("symbol");
        return route.fulfill({ json: FUNDING_ROWS.filter((row) => !symbol || row.symbol === symbol || row.symbol === `${symbol}-USDT`) });
      }
      case "GET /Arbitrage/funding/pair":
        return route.fulfill({ json: fundingRow(query.get("symbol")!, query.get("shortExchange")!, query.get("longExchange")!) });
      case "GET /Arbitrage/futures":
        return route.fulfill({ json: FUTURES_ROWS });
      case "GET /Arbitrage/coins":
        return route.fulfill({ json: ["ETH-USDT", "PEPE-USDT"] });
      case "GET /OrderBook":
        return route.fulfill({ json: orderBook(query.get("exchange")!, query.get("symbol")!) });
      case "GET /History":
        return route.fulfill({ json: query.get("exchanges")!.split(",").flatMap((exchange) => history(query.get("symbol")!, exchange)) });
      case "GET /Positions":
        return route.fulfill({ json: this.positions.filter(({ closedAtUtc }) => (closedAtUtc == null) === (query.get("status") === "open")) });
      case "POST /Positions": {
        const body = request.postDataJSON() as SavePosition;
        this.saved.push(body);
        const created: Position = { ...body, id: "22222222-2222-2222-2222-222222222222", openedAtUtc: body.openedAtUtc ?? NOW.toISOString(), closedAtUtc: null, note: body.note ?? null };
        this.positions.push(created);
        return route.fulfill({ status: 201, json: created });
      }
      case `GET /Positions/${position?.id}`:
        return route.fulfill({ json: position });
      case `POST /Positions/${position?.id}/close`:
        position!.closedAtUtc = NOW.toISOString();
        return route.fulfill({ json: position });
    }
    // Coins without an icon show their first letter.
    if (path.startsWith("/Coins/")) return route.fulfill({ status: 404 });
    this.unknown.push(name);
    return route.fulfill({ status: 501 });
  }
}

/** Every test gets the fake backend and fixed time, and fails on a script error or an unknown request. */
export const test = base.extend<{ api: FakeApi }>({
  api: [async ({ page }, run) => {
    const api = new FakeApi();
    const errors: string[] = [];
    page.on("pageerror", (error) => errors.push(error.message));
    await page.clock.setFixedTime(NOW);
    await api.install(page);
    await run(api);
    expect(errors, "script errors on the page").toEqual([]);
    expect(api.unknown, "requests the fake API does not know").toEqual([]);
  }, { auto: true }],
});

/** A line of a terminal: its label and value. */
export const terminalLine = (page: Page, label: string) =>
  page.locator("div").filter({ has: page.locator("> span:first-child").filter({ hasText: new RegExp(`^${label.replaceAll("+", "\\+")}$`) }) }).last();

export { expect };
