# Принципы разработки backend

В FundingMonitor связанные части сценария лежат рядом, а путь от входа до результата читается по прямым вызовам. Эти принципы описывают практики, которые уже используются в проекте.

## Сценарии и границы модулей

- **Модульный монолит.** Один `ApiHost` подключает бизнес-модули. Синхронный доступ к возможностям другого модуля проходит через его `Contracts`. Хранение остаётся внутри модуля-владельца. [ADR 0012](../adr/0012-strict-modular-monolith.md)
- **Вертикальные срезы.** Группируем код по сценарию. Например, `GetFundingArbitrage` объединяет обработчик, параметры, DTO и расчёт фандинга. Правила построения пар используются обоими срезами через `ArbitrageQuotes`. [Arbitrage](modules/arbitrage.md)
- **Прямые вызовы и интерфейсы на границах.** Внутри арбитража контроллер получает конкретный обработчик, а обработчик — детектор. Контракт `ICurrentMarketDataModule` служит для чтения ставок из другого модуля, а `IExchangeGateway` объединяет реализации для трёх бирж. [ArbitrageController](../../src/Modules/Arbitrage/ArbitrageController.cs) · [ExchangeIntegration](modules/exchange-integration.md)
- **Совместное размещение связанных операций.** Фильтрация, сортировка и ручной маппинг в DTO находятся в одном обработчике. Это позволяет проследить, как формируется ответ, и увидеть источник каждого поля. [GetFundingArbitrageHandler](../../src/Modules/Arbitrage/GetFundingArbitrage/GetFundingArbitrageHandler.cs)

## Ошибки, данные и проверки

- **Явные исходы операции.** Контроллер арбитража проверяет пороги и возвращает `ValidationProblem` до вызова обработчика. Контракт загрузки данных биржи возвращает `Result<T>`. Обработка HTTP-ошибок зависит от сценария: проверка обязательного `symbol` в истории проходит через `ArgumentException` и middleware. [ArbitrageController](../../src/Modules/Arbitrage/ArbitrageController.cs) · [ExchangeMarketDataModule](../../src/Modules/ExchangeIntegration/ExchangeMarketDataModule.cs) · [HistoryController](../../src/Modules/HistoricalRates/GetHistory/HistoryController.cs)
- **Хранение с явной границей транзакции.** В `CurrentMarketData` операция `StoreSnapshotAsync` объединяет сохранение снимка ставок и запись событий Outbox в одной транзакции. В `HistoricalRates` репозиторий предоставляет чтение и сохранение истории. [CurrentMarketData](modules/current-market-data.md) · [HistoricalRates](modules/historical-rates.md)
- **Интеграционные тесты на PostgreSQL.** Запись ставок и Outbox проверяется на PostgreSQL через Testcontainers. Формулы арбитража проверяются отдельными модульными тестами. [CurrentMarketDataOutboxTests](../../tests/FundingMonitor.CurrentMarketData.IntegrationTests/Outbox/CurrentMarketDataOutboxTests.cs) · [ArbitrageCalculatorTests](../../tests/FundingMonitor.Arbitrage.UnitTests/ArbitrageCalculatorTests.cs)
- **Управляемое время.** `TimeProvider` задаёт текущее время при проверке свежести ставок и создании сообщения для очереди ошибок истории. В тестах часы можно подменить, чтобы воспроизводить сценарии устаревания и проверять точное время сообщения. [StaleCurrentRatesTests](../../tests/FundingMonitor.ApiHost.IntegrationTests/Endpoints/FundingRates/StaleCurrentRatesTests.cs) · [HistoricalMessageProcessorTests](../../tests/FundingMonitor.HistoricalRates.UnitTests/HistoricalMessageProcessorTests.cs)
