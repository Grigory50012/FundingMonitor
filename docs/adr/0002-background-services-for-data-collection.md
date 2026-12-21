# ADR 0002: Фоновые сервисы (BackgroundService) для сбора данных с бирж

**Статус**: Принято  
**Дата**: 2026-06-14

> **Обновление 2026-12-09.** Решение использовать `BackgroundService` в силе, детали ниже устарели. Текущие ставки собирает `CurrentCollectionBackgroundService` раз в 3 секунды по общему для всех бирж таймеру. Историю собирает цикл `HistoryCollectionBackgroundService` (проверка каждые 10 секунд) без RabbitMQ ([ADR 0014](0014-history-collection-loop-without-broker.md)). Также работают `HistoricalRatesCleanupService` (удаление старой истории) и `FundingHistoryRefreshService` (кэш истории для арбитража, [ADR 0016](0016-arbitrage-computed-once-per-quotes.md)). Ниже сохранено исходное решение.

## Контекст

Нужно периодически опрашивать API бирж (Binance, Bybit, OKX) для получения:
- Текущих ставок финансирования (каждые 10 секунд)
- Исторических данных (по событию изменения ставки/нового символа)

Варианты: Hangfire, Quartz, Hosted Services (IHostedService/BackgroundService), внешние cron-джобы.

## Решение

Используем **`BackgroundService` (ASP.NET Core Hosted Services)** — встроенные в .NET Generic Host.

Два сервиса:
1. `CurrentCollectionBackgroundService` — интервал 10 сек, параллельный опрос 3 бирж
2. `HistoricalCollectionBackgroundService` — запускает отдельные RabbitMQ worker pools по биржам с configurable concurrency и `prefetch = 1`

Запускаются автоматически при старте хоста, поддерживают graceful shutdown через `CancellationToken`.

## Последствия

✅ **Плюсы**:
- Не требуются отдельные Hangfire или Quartz workers
- Простая отладка — это просто C# классы в том же процессе
- Единое логирование, DI, конфигурация
- Graceful shutdown из коробки

❌ **Минусы**:
- При масштабировании (несколько инстансов API) — дублирование сбора
- Нет встроенного ретрая/планирования (пишем сами)
- Нет дашборда мониторинга джобов

## Альтернативы

| Вариант | Причина отказа |
|---------|----------------|
| Hangfire | Overkill для 2 джобов, требует БД/Redis, лишний вес |
| Quartz.NET | Сложная конфигурация, избыточен для простых интервалов |
| Внешний cron / systemd | Разрыв деплоя, сложнее управлять средой |
| Temporal / Orkes | Слишком сложно для текущих нужд |

## Планы на будущее

При горизонтальном масштабировании API нужно отдельно спроектировать ownership текущего collection cycle; RabbitMQ consumers допускают масштабирование, но producer coordination в текущую версию не входит.
