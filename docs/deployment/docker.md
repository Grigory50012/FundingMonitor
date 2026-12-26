# FundingMonitor — Docker

Docker Compose поднимает инфраструктуру; backend и frontend запускаются отдельно.

## Компоненты

| Сервис | Порты | Назначение |
| --- | --- | --- |
| PostgreSQL 17 | `5432` | История выплат (schema `historical_rates`) и позиции (schema `positions`) |

## Запуск

```bash
docker compose up -d --remove-orphans
docker compose ps
```

Контейнер `funding_monitor_db` должен перейти в состояние `healthy`.

## Управление и логи

```bash
docker compose logs -f
docker compose logs -f postgres
docker compose down
```

`docker compose down` сохраняет данные. Команда `docker compose down -v` удаляет volume `postgres_data`; использовать её только когда данные действительно больше не нужны.

## PostgreSQL

```bash
docker exec -it funding_monitor_db psql -U postgres -d funding_monitor
```

```sql
\dt historical_rates.*
\dt positions.*
SELECT * FROM historical_rates."__EFMigrationsHistory" ORDER BY "MigrationId" DESC;
```

В базе две схемы модулей — `historical_rates` и `positions`, у каждой своя таблица `__EFMigrationsHistory`; текущие котировки хранятся в памяти ApiHost. Миграции применяет только `DatabaseMigrator`; ApiHost не изменяет схему при старте.

## Запуск backend и проверка

После готовности Compose из корня репозитория выполните:

```bash
dotnet run --project src/FundingMonitor.DatabaseMigrator
dotnet run --project src/FundingMonitor.ApiHost --no-launch-profile -- --urls http://127.0.0.1:5000 --environment Development
```

ApiHost запускается только после успешного завершения migrator. Эта команда выбирает HTTP на IPv4 без HTTPS launch profile и подходит для проверки backend отдельно. Для работы с frontend запускайте `dotnet run --project src/FundingMonitor.ApiHost` со стандартным launch profile: dev-прокси Vite обращается напрямую к `https://localhost:5001`. В Development доступны Scalar `/scalar` и OpenAPI `/openapi/v1.json`. Во втором терминале проверьте реальные ответы HTTP-only запуска:

```bash
curl --noproxy "*" http://127.0.0.1:5000/openapi/v1.json
curl --noproxy "*" http://127.0.0.1:5000/api/v1/Arbitrage/funding
curl --noproxy "*" http://127.0.0.1:5000/health
```

На Windows используйте `curl.exe`. При исправной системе ожидается HTTP 200; один занятый порт не доказывает работоспособность. `/health` возвращает JSON с общим статусом и результатом каждой проверки:

- `history-database` — отвечает ли база истории (`Unhealthy`, если нет);
- `current-quotes` — есть ли свежие котировки по каждой бирже: `Degraded` в первые секунды после старта и когда одна из бирж не отвечает дольше `DeactivateMissingAfterMinutes`, `Unhealthy`, когда свежих котировок нет ни по одной бирже.

`Healthy` и `Degraded` отвечают HTTP 200, `Unhealthy` — 503. Пример: `{"status":"Degraded","checks":{"current-quotes":{"status":"Degraded","description":"No fresh quotes from OKX for over 5 min."},"history-database":{"status":"Healthy","description":"The history database answers."}}}`. Работу сборщиков показывают логи: первые котировки каждой биржи, сбой и восстановление, итог прохода истории по бирже, когда было что собирать. Frontend запускается командой `npm run dev` из `frontend/FundingMonitor.Web`.

## Production

Перед production deployment:

- задать `AllowedHosts` в `appsettings.json` ApiHost: по умолчанию API отвечает только под именами `localhost`, `127.0.0.1` и `[::1]`, на остальные — `400`;
- не открывать API по сети без входа: в нём есть личные данные ([Positions](../architecture/modules/positions.md));
- заменить credentials PostgreSQL;
- хранить secrets вне tracked configuration;
- ограничить доступ к `5432`;
- настроить backup PostgreSQL.

## Обновление

Запускается ровно один экземпляр ApiHost: текущие котировки и состояние сбора истории хранятся в памяти процесса. При обновлении остановить старый ApiHost, выполнить DatabaseMigrator и запустить новую версию; не запускать старую версию одновременно с миграцией или новой версией.

Версия от 2026-12-08 больше не использует RabbitMQ ([ADR 0014](../adr/0014-history-collection-loop-without-broker.md)). Таблицу `current_rates."OutboxMessages"` удаляет `DatabaseMigrator` вместе со всей schema `current_rates` (см. ниже). Контейнер и volume прежнего брокера новой версии не нужны; после обновления их можно удалить:

```bash
docker rm -f funding_monitor_rabbitmq
docker volume rm fundingmonitor_rabbitmq_data
```

Сообщения, оставшиеся в очередях, терять не жалко: первый проход сбора истории сам соберёт всё, чего не хватает.

Версия от 2026-12-09 хранит текущие котировки в памяти ([ADR 0015](../adr/0015-current-market-data-in-memory.md)): `DatabaseMigrator` удаляет schema `current_rates` вместе с таблицей котировок. Новая версия заполняет котировки за несколько секунд после старта; до первого ответа бирж таблица арбитража пустая.

## Восстановление схем и доступ к frontend

ApiHost не применяет миграции. После удаления схем остановите backend, запустите DatabaseMigrator, затем ApiHost. Мигратор создаёт актуальные таблицы, но не восстанавливает удалённые данные.

Frontend запускается командой npm run dev из frontend/FundingMonitor.Web. Открывайте http://127.0.0.1:5173 — Vite привязан к IPv4. При отказе подключения проверьте адрес и порт в выводе Vite.
