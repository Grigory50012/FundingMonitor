import { expect, terminalLine as line, test } from "./fakeApi";

test("a row opens the pair: live prices, history APR and the way back", async ({ page }) => {
  await page.goto("/");
  await page.locator("tbody").nth(1).locator("tr").nth(1).click();
  await expect(page).toHaveURL("/pair/ETH-USDT/Binance/Bybit");
  await expect(page.getByRole("heading", { name: "Терминал входа" })).toBeVisible();
  await expect(page.locator("tbody")).toContainText("+0,4988%");

  // The rates have not changed for 31 days, so every period gives the current APR.
  const summary = page.getByRole("region", { name: "APR по биржам" });
  await expect(summary).toContainText("32,85%");
  await expect(summary).toContainText("10,95%");
  await expect(summary.getByText("+21,90%")).toHaveCount(7);
  await expect(page.locator(".recharts-surface").first()).toBeVisible();

  await page.getByRole("button", { name: "← Арбитраж" }).click();
  await expect(page).toHaveURL("/");
  await expect(page.locator("tbody")).toHaveCount(2);
});

test("the entry terminal prices both legs through the books", async ({ page }) => {
  await page.goto("/pair/ETH-USDT/Binance/Bybit");
  // 4010 $ at the middle price of 2005 is two coins: one at the best price, one 2 $ worse.
  await page.getByRole("textbox", { name: /^Размер каждой ноги/ }).fill("4010");
  await expect(line(page, "Short Bybit")).toContainText("2 ETH");
  await expect(line(page, "Маржа")).toContainText("1 340,00 $ + 1 333,33 $");
  await expect(line(page, "Спред цены на входе")).toContainText("+20,00 $");
  await expect(line(page, "Комиссии вход + выход")).toContainText("−8,42 $");
  await expect(line(page, "Проскальзывание вход + выход")).toContainText("−8,00 $");
  await expect(line(page, "Итого")).toContainText("+3,58 $");
  await expect(line(page, "Доход в сутки")).toContainText("+2,42 $");
});

test("an address without two different exchanges gives a message", async ({ page }) => {
  await page.goto("/pair/ETH-USDT/Binance/Binance");
  await expect(page.getByText("Пара не найдена")).toBeVisible();
});
