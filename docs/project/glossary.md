---
type: project
status: active
updated: 2026-12-07
---

# Глоссарий

## Funding Rate

Периодическая ставка платежа между long- и short-позициями на рынках perpetual futures.

## APR

Годовая процентная ставка, рассчитанная из периодических funding rates.

## Арбитражная возможность

Разница между funding rates на разных биржах, которую стоит проверить как потенциальную возможность.

## Exchange Gateway

Адаптер модуля `ExchangeIntegration` (`IExchangeGateway`, реализации `*ExchangeGateway` в `Gateways/`), который получает funding data и цены из API конкретной биржи через её SDK.

## Snapshot

Наблюдение текущего состояния в конкретный момент. `CurrentRateSnapshot` — одна нормализованная ставка, полученная от биржи; `CurrentMarketDataStore.Store` заменяет в памяти целый успешный набор ставок одной биржи. Это не историческая выплата и не integration event.
