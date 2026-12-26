# Positions

Модуль хранит арбитражные позиции, которые пользователь заносит сам ([ADR 0018](../../adr/0018-manual-positions-module.md)). `ApiHost` подключает проект `FundingMonitor.Positions` через `AddPositionsModule`, `DatabaseMigrator` — через `AddPositionsPersistence`. На другие модули он не ссылается: позицию и рыночные данные соединяет фронтенд. Позицию в её направлении он получает из `GET /api/v1/Arbitrage/funding/pair` ([Arbitrage](arbitrage.md#getfundingpair)).

## Позиция

Позиция — две ноги одной монеты на разных биржах. Хранится в `positions."Positions"` ([схема](../../database-schema.md#позиции)):

- `symbol` — монета под общим именем (`PEPE-USDT`); `shortSymbol` и `longSymbol` — символы бирж (`1000PEPE-USDT`), их фронтенд берёт из строки пары при сохранении.
- `shortQuantity`, `longQuantity`, `shortEntryPrice`, `longEntryPrice` — размер и средняя цена входа ноги в единицах символа биржи, как их показывает биржа. У ног они свои: исполнения на двух биржах не совпадают, а неровный хедж надо видеть. На OKX размер вводится в монетах, а не в контрактах.
- `openedAtUtc` — время входа (по умолчанию момент записи); `closedAtUtc` — время закрытия, `null` у открытой позиции; `note` — заметка до 500 символов.

Владельца у записи нет: пользователь один. Когда появятся пользователи, владелец добавится одной миграцией ([бэклог](../../project/backlog.md#пользователи)).

## HTTP

| Метод | Путь | Что делает |
| --- | --- | --- |
| GET | `/api/v1/Positions?status=open\|closed` | Открытые позиции, новые первыми; `closed` — закрытые, последние закрытые первыми. Другое значение — `400` |
| GET | `/api/v1/Positions/{id}` | Одна позиция; `404`, если её нет |
| POST | `/api/v1/Positions` | Новая позиция, `201` |
| PUT | `/api/v1/Positions/{id}` | Новые значения: после докупки или частичного закрытия. Без `openedAtUtc` время входа не меняется |
| POST | `/api/v1/Positions/{id}/close` | Отмечает позицию закрытой сейчас; запись остаётся для будущего журнала |
| DELETE | `/api/v1/Positions/{id}` | Удаляет запись, внесённую по ошибке, `204` |

Проверка запроса: монета и символы ног вида `BTC-USDT`, не длиннее 64 символов, биржи из поддерживаемых и разные, размеры и цены не меньше 10⁻¹² и меньше 10¹⁶ (границы `numeric(28,12)`: меньшее сохранилось бы нулём), время входа не в будущем (допуск 5 минут на расхождение часов), заметка не длиннее 500 символов; иначе `400` с ошибками полей.

Это личные данные, а входа в приложении нет, поэтому CORS в `ApiHost` не включён: чужой сайт, открытый в том же браузере, не может прочитать, изменить или удалить позиции. Фронтенду CORS не нужен, он обращается к API через свой адрес (прокси Vite). До 2026-12-26 были разрешены любые сайты. Обход через чужой домен, направленный на этот компьютер (DNS rebinding), закрывает `AllowedHosts`: API отвечает только под именами `localhost`, `127.0.0.1` и `[::1]`.

## Где смотреть код

- [HTTP-вход и проверка](../../../src/Modules/Positions/PositionsController.cs) · [DTO](../../../src/Modules/Positions/PositionDto.cs)
- [DbContext](../../../src/Modules/Positions/Persistence/PositionsDbContext.cs) · [репозиторий](../../../src/Modules/Positions/Persistence/PositionsRepository.cs) · [миграции](../../../src/Modules/Positions/Persistence/Migrations)
- [Тесты эндпоинтов](../../../tests/FundingMonitor.ApiHost.IntegrationTests/Endpoints/Positions/PositionsTests.cs)
