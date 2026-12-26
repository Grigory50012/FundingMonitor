# FundingMonitor.Web

Frontend FundingMonitor: React 19, TypeScript, Vite 7, Tailwind CSS 4.

Этот README нужен как быстрый вход в frontend-модуль. Подробная документация ведётся в `docs/` и Obsidian.

## Команды

```bash
npm install
npm run dev
npm run build
npm run lint
npm test
npm run test:e2e             # главные сценарии в браузере, API не нужен
npm run preview
npm run generate:api-types   # типы API, при запущенном backend
```

Dev server:

```text
http://127.0.0.1:5173
```

Vite привязан к IPv4 `127.0.0.1` через `server.host` в `vite.config.ts`. При `ERR_CONNECTION_REFUSED` проверьте вывод `npm run dev` и фактический порт; запросы `/api` проксируются напрямую на backend `https://localhost:5001`, без перенаправления с HTTP. Запускайте ApiHost со стандартным launch profile: он слушает и HTTPS. `secure: false` применяется только к локальному dev-прокси, чтобы Node принимал сертификат разработки ASP.NET Core.

## Структура

- `src/app/` — `providers/` (точка подключения application-level providers) и `ErrorBoundary` (сообщение вместо пустой страницы при сбое отрисовки).
- TanStack Query управляет кэшем истории и APR: обновление в `HH:01`, проверка устаревания при возврате во вкладку и восстановлении сети, три повторные попытки при ошибке. Фоновое обновление сохраняет текущие данные на экране.
- Частоту автообновления (3, 5, 10 или 30 секунд, по умолчанию 5) выбирает пользователь, она общая для всех страниц. Таймер dashboard с этой частотой обновляет в активной вкладке арбитраж фандинга, таймер страницы пары — строки её монеты (живые ставки графика). Текущие ставки не опрашиваются: список монет для полей выбора загружает `useCoins` (`/Arbitrage/coins`): один раз, а пока сервер не ответил — повторяет раз в 30 секунд. При остановленном автообновлении таймер ничего не запускает. Вкладка «Фьючерсы» опрашивает `/Arbitrage/futures` сама, с той же частотой. Страницы арбитража по 25/50/100 монет формируются на клиенте после группировки и сортировки.
- `src/entities/` — доменные UI-сущности.
- `src/features/` — feature-owned API, hooks, компоненты и модели: `arbitrage`, `filters`, `historical-rates`, `positions`, `refresh`, `terminal`.
- `src/shared/` — переиспользуемые UI, API client, hooks и helper-функции.
- `src/widgets/` — страницы: `dashboard` (главная), `pair-analysis` (анализ пары), `positions` («Мои позиции» и страница позиции).

## Документация

- [Documentation Index](../../docs/index.md)
- [Frontend Components](../../docs/frontend/components/index.md)
- [Project Overview](../../docs/project/overview.md)
- [Architecture](../../docs/architecture/index.md)
