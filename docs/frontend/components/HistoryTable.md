# HistoryTable

Таблица APR по периодам под графиком истории.

## Реальная реализация

```text
frontend/FundingMonitor.Web/src/features/historical-rates/HistoryAprSummary.tsx
frontend/FundingMonitor.Web/src/features/historical-rates/aprStats.ts
```

## Поведение

- Данные считает `calculateAprStats` в `DashboardPage` из истории выбранной пары (`useHistoryRates`), отдельного запроса к API нет.
- APR за скользящие окна 1, 2, 3, 7, 14, 21, 30 дней: `Sum(FundingRate) × 100 × 365 / days` по выплатам в `(now − days, now]`. Пересчитывается при обновлении истории и раз в минуту.
- Строки: Short, Long (цвета ролей из `historySeriesPresentation.ts`) и «Спред APR» = Short − Long.
- Колонка выбранного периода подсвечена; клик по заголовку колонки меняет период графика.
- Если история биржи не доходит до начала окна, значение бледное со звёздочкой, подсказка показывает, за сколько дней есть данные.
- В подсказке ячейки: сумма ставок, число выплат и средняя ставка.

## Связанные заметки

- [[HistoryPanel]]
- [[index|Frontend Components]]
