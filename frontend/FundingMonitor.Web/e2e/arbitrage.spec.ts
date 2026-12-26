import { expect, test } from "./fakeApi";

// One tbody per pair: Short in the first row, Long in the second.
const pair = "tbody";

test("the table shows each coin's best pair, Short first, with prices and income", async ({ page }) => {
  await page.goto("/");
  const pairs = page.locator(pair);
  await expect(pairs).toHaveCount(2);

  // The best APR comes first; Binance lists the coin per thousand, the spread is per one coin.
  const pepe = pairs.nth(0);
  await expect(pepe).toContainText("PEPE");
  await expect(pepe.locator("tr").nth(0)).toContainText("Short");
  await expect(pepe.locator("tr").nth(0)).toContainText("Binance");
  await expect(pepe.locator("tr").nth(0)).toContainText("×1000");
  await expect(pepe).toContainText("+0,1001%");
  await expect(pepe).toContainText("87,6%");

  // The API lists Binance first, but Bybit is short here.
  const [short, long] = [pairs.nth(1).locator("tr").nth(0), pairs.nth(1).locator("tr").nth(1)];
  await expect(short).toContainText("Short");
  await expect(short).toContainText("Bybit");
  await expect(short).toContainText("$2 010,00");
  await expect(short).toContainText("об. $850K · OI $2M");
  await expect(short).toContainText("+0,4988%");
  await expect(short).toContainText("0,0300%");
  await expect(short).toContainText("через 5ч 30м");
  await expect(short).toContainText("0,06%");
  await expect(short).toContainText("21,9%");
  await expect(long).toContainText("Long");
  await expect(long).toContainText("Binance");
  await expect(long).toContainText("$2 000,00");
  await expect(long).toContainText("0,0100%");
});

test("other pairs of a coin open and close in place", async ({ page }) => {
  await page.goto("/");
  await page.getByRole("button", { name: "+1 пара" }).click();
  await expect(page.locator(pair)).toHaveCount(3);
  await expect(page.locator(pair).nth(2)).toContainText("OKX");
  await expect(page).toHaveURL("/");
  await page.getByRole("button", { name: "скрыть", exact: true }).click();
  await expect(page.locator(pair)).toHaveCount(2);
});

test("the coin filter reaches the server and survives a reload", async ({ page, api }) => {
  await page.goto("/");
  await page.getByRole("combobox", { name: "Монета" }).fill("eth");
  await page.keyboard.press("Enter");
  await expect(page.locator(pair)).toHaveCount(1);
  await expect(page.locator(pair)).toContainText("ETH");
  expect(api.fundingQueries.at(-1)).toContain("symbol=ETH");

  await page.reload();
  await expect(page.locator(pair)).toHaveCount(1);
  await page.getByRole("button", { name: "Сбросить" }).click();
  await expect(page.locator(pair)).toHaveCount(2);
});

test("a hidden coin leaves the table and stays hidden after a reload", async ({ page }) => {
  await page.goto("/");
  await page.locator(pair).nth(0).hover();
  await page.getByRole("button", { name: "Скрыть PEPE" }).click();
  await expect(page.locator(pair)).toHaveCount(1);
  await page.reload();
  await expect(page.locator(pair)).toHaveCount(1);
  await expect(page.locator(pair)).toContainText("ETH");
});

test("the futures tab shows price spreads", async ({ page }) => {
  await page.goto("/");
  await page.getByRole("tab", { name: "Фьючерсы" }).click();
  await expect(page).toHaveURL("/?tab=futures");
  await expect(page.locator(pair)).toHaveCount(1);
  await expect(page.locator(pair)).toContainText("+0,4988%");
});

test("a failing server gives a message, not an empty page", async ({ page, api }) => {
  api.fail("GET /Arbitrage/funding");
  await page.goto("/");
  await expect(page.getByRole("alert")).toBeVisible({ timeout: 15_000 });
  await expect(page.getByRole("tab", { name: "Фандинг" })).toBeVisible();
});
