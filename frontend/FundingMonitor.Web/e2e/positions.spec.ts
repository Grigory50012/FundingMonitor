import type { Page } from "@playwright/test";
import { expect, terminalLine as line, test } from "./fakeApi";
import { ETH_POSITION } from "./marketData";

const position = (page: Page) => page.getByLabel("Позиция ETH");

test("a position is added by hand; a wrong field is marked and nothing is sent", async ({ page, api }) => {
  await page.goto("/positions");
  await expect(page.getByText("Открытых позиций нет")).toBeVisible();
  await page.getByRole("button", { name: "+ Добавить" }).click();
  await page.getByRole("combobox", { name: /^Монета пары/ }).fill("eth");
  await page.getByRole("group", { name: "Биржа Short" }).getByRole("button", { name: "Bybit" }).click();
  await page.getByRole("group", { name: "Биржа Long" }).getByRole("button", { name: "Binance" }).click();
  await expect(page.getByText("Символы: Bybit ETH-USDT, Binance ETH-USDT")).toBeVisible();
  await page.getByRole("textbox", { name: /^Размер ноги Short/ }).fill("2");
  await page.getByRole("textbox", { name: /^Средняя цена входа Short/ }).fill("2050");
  await page.getByRole("textbox", { name: /^Средняя цена входа Long/ }).fill("2 040,5");
  const longSize = page.getByRole("textbox", { name: /^Размер ноги Long/ });

  await page.getByRole("button", { name: "Сохранить" }).click();
  await expect(longSize).toHaveAttribute("aria-invalid", "true");
  expect(api.changes).toEqual([]);

  await longSize.fill("2");
  await page.getByRole("button", { name: "Сохранить" }).click();
  await expect(position(page)).toBeVisible();
  await expect(page.getByRole("button", { name: "Сохранить" })).toBeHidden();
  expect(api.saved).toEqual([{
    symbol: "ETH-USDT", shortExchange: "Bybit", shortSymbol: "ETH-USDT", longExchange: "Binance", longSymbol: "ETH-USDT",
    shortQuantity: 2, longQuantity: 2, shortEntryPrice: 2050, longEntryPrice: 2040.5,
    // 13:30 in Moscow, the time the form opened with.
    openedAtUtc: "2026-12-26T10:30:00.000Z", note: null,
  }]);
});

test("the entry terminal hands its calculation over to the position form", async ({ page, api }) => {
  await page.goto("/pair/ETH-USDT/Binance/Bybit");
  await page.getByRole("textbox", { name: /^Размер каждой ноги/ }).fill("4010");
  await expect(line(page, "Спред цены на входе")).toContainText("+20,00 $");
  // The books have arrived: the entry prices come from them.
  await expect(line(page, "Проскальзывание вход + выход")).toBeVisible();
  await page.getByRole("button", { name: "Отслеживать позицию" }).click();
  await expect(page).toHaveURL("/positions");
  await page.getByRole("button", { name: "Сохранить" }).click();
  await expect(position(page)).toBeVisible();
  expect(api.saved).toHaveLength(1);
  expect(api.saved[0]).toMatchObject({
    shortExchange: "Bybit", longExchange: "Binance", shortQuantity: 2, longQuantity: 2, shortEntryPrice: 2009, longEntryPrice: 2001,
  });
});

test("a position opens from the list, shows what closing gives, and is closed", async ({ page, api }) => {
  api.positions = [{ ...ETH_POSITION }];
  await page.goto("/positions");
  await expect(position(page)).toContainText("+82,00 $");
  await expect(position(page)).toContainText("−80,00 $");
  await expect(position(page)).toContainText("+21,90%");
  await position(page).click();
  await expect(page).toHaveURL(`/positions/${ETH_POSITION.id}`);

  // Two coins per leg: bought back at 2012 and sold at 1998 on average.
  await expect(line(page, "Short Bybit")).toContainText("+76,00 $");
  await expect(line(page, "Long Binance")).toContainText("−84,00 $");
  await expect(line(page, "Спред цены на выход")).toContainText("+0,70%");
  await expect(line(page, "Проскальзывание")).toContainText("−4,00 $");
  await expect(line(page, "Комиссии выхода")).toContainText("−4,21 $");
  await expect(line(page, "Итого при закрытии")).toContainText("−12,21 $");

  // Closing asks once more; "Отмена" sends nothing.
  await page.getByRole("button", { name: "Закрыть позицию" }).click();
  await page.getByRole("button", { name: "Отмена" }).click();
  expect(api.changes).toEqual([]);
  await page.getByRole("button", { name: "Закрыть позицию" }).click();
  await page.getByRole("button", { name: "Закрыть", exact: true }).click();
  await expect(page).toHaveURL("/positions");
  await expect(page.getByText("Открытых позиций нет")).toBeVisible();
  expect(api.changes).toEqual([`POST /Positions/${ETH_POSITION.id}/close`]);
});

test("a failed closing is named and the position stays", async ({ page, api }) => {
  api.positions = [{ ...ETH_POSITION }];
  api.fail(`POST /Positions/${ETH_POSITION.id}/close`);
  await page.goto(`/positions/${ETH_POSITION.id}`);
  await page.getByRole("button", { name: "Закрыть позицию" }).click();
  await page.getByRole("button", { name: "Закрыть", exact: true }).click();
  await expect(page.getByText("Не удалось закрыть позицию")).toBeVisible();
  await expect(page).toHaveURL(`/positions/${ETH_POSITION.id}`);
  await page.goto("/positions");
  await expect(position(page)).toBeVisible();
});
