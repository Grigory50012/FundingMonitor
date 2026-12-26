# Contributing to FundingMonitor

Спасибо за интерес к проекту! Приветствуем любые вклады: баг-репорты, фичи, улучшения docs, рефакторинг.

---

## Quick Start

```bash
# 1. Fork & Clone
git clone https://github.com/YOUR_FORK/FundingMonitor.git
cd FundingMonitor

# 2. Infrastructure
docker compose up -d --remove-orphans

# 3. Backend
dotnet restore
dotnet run --project src/FundingMonitor.DatabaseMigrator
dotnet run --project src/FundingMonitor.ApiHost

# 4. Frontend
cd frontend/FundingMonitor.Web
npm install
npm run dev
```

---

## Development Workflow

### 1. Ветвление

```
develop
  └── feature/short-description     # Новые фичи
  └── fix/short-description         # Багфиксы
  └── docs/short-description        # Документация
  └── refactor/short-description    # Рефакторинг
  └── chore/short-description       # Зависимости, конфиг, CI
```

Имена веток: `kebab-case`, префикс обязателен. Разработка идёт в `develop`; `master` — ветка по умолчанию на GitHub, в неё попадают изменения из `develop`.

### 2. Коммиты

**Conventional Commits** (в формате `type(scope): description`):

| Type | Когда использовать |
|------|-------------------|
| `feat` | Новая функциональность |
| `fix` | Исправление бага |
| `docs` | Только документация |
| `refactor` | Рефакторинг без изменения поведения |
| `perf` | Оптимизация производительности |
| `test` | Добавление/изменение тестов |
| `chore` | Зависимости, конфиг, tooling |
| `ci` | CI/CD пайплайны |

Примеры:
```
feat(api): add arbitrage opportunities endpoint
fix(collector): handle null funding rate from Bybit
docs(adr): add ADR 0014 for rate limiting
refactor(core): extract exchange parser to separate class
```

### 3. Pull Request

1. Создайте PR в `develop`
2. Заполните описание PR: что изменилось, зачем и как проверено
3. Убедитесь, что проходят проверки:
   - `dotnet build` — сборка
   - `dotnet test` — тесты (если есть)
   - `npm run lint` — frontend линтинг
   - `npm test` — frontend тесты (`node --test`)
   - `npm run test:e2e` — главные сценарии в браузере (Playwright)
   - `npm run build` — frontend сборка

   GitHub запускает те же проверки сам на каждый PR и push в `develop` и `master` ([ci.yml](.github/workflows/ci.yml)); результат — на вкладке Actions. Снимки экрана упавших сценариев браузера приложены к запуску (`e2e-results`).
4. Минимум 1 approval от maintainer
5. Squash & merge

---

## Code Style

### Backend (C#)

- **Настройки сборки** — общие для всех проектов, в `Directory.Build.props`; в `.csproj` только то, что нужно одному проекту
- **Версии пакетов** — только в `Directory.Packages.props`; в `.csproj` — `<PackageReference Include="…" />` без версии
- **Предупреждения** — ошибки сборки; исключение — сообщения NuGet об уязвимых пакетах: новая уязвимость не должна останавливать сборку неизменённого кода
- **Nullable** — `enable` везде, избегайте `!` и `?` без нужды
- **Implicit usings** — включены
- **Records** — предпочтительнее классов для DTO/Entities
- **Primary constructors** — используйте где уместно
- **Pattern matching** — `is`, `switch` expressions
- **Async suffix** — всегда `Async` для асинхронных методов
- **CancellationToken** — передавайте во все async методы

**Форматирование** (dotnet format):
```bash
dotnet format --verify-no-changes  # Проверка
dotnet format                      # Автоисправление
```

### Frontend (TypeScript/React)

- **ESLint** — настроен в `frontend/FundingMonitor.Web`
- **Скрипты**:
  ```bash
  npm run lint      # Проверка
  npm test          # Тесты логики через node --test
  npm run test:e2e  # Главные сценарии в браузере
  npm run build     # Сборка + проверка типов
  ```
- **TypeScript**: `strict: true`, избегайте `any`
- **Компоненты**: Functional + Hooks, именуйте `PascalCase`
- **Структура**: `app`, `widgets`, `features`, `entities`, `shared`; хуки с префиксом `use` лежат рядом с фичей или виджетом, которые их используют
- **Логика**: выносите из компонентов и хуков в `*Model.ts`: она покрыта тестами подробно, а компоненты — только главными сценариями в браузере
- **API типы**: `npm run generate:api-types` обновляет `src/types/generated/api.ts` из работающего `https://localhost:5001/openapi/v1.json`; Axios client остаётся ручным. Если забыть обновить файл после изменения DTO, упадёт CI: он сверяет типы с API

---

## Architecture Guidelines

### Новые биржи (Exchange)

1. Добавьте gateway `*ExchangeGateway` (реализация `IExchangeGateway`) в `src/Modules/ExchangeIntegration/Gateways`.
2. Используйте публичные интерфейсы `ExchangeIntegration.Contracts`; SDK-типы не должны выходить за пределы модуля `ExchangeIntegration`.
3. Зарегистрируйте адаптер в DI модуля и добавьте биржу в каталог поддерживаемых бирж; сбор текущих ставок и истории подхватит её сам.
4. Проверьте нормализацию и модульные тесты. Другие модули используют только Contracts.

### Новые Background Services

1. Наследуйтесь от `BackgroundService`
2. Инжектируйте `ILogger<T>`, сервисы через конструктор
3. Уважайте `CancellationToken` — проверяйте в циклах
4. Размещайте сервис в слайсе модуля-владельца (например, `CollectHistoricalRates/`) и регистрируйте через DI этого модуля

### Database Changes

1. Измените persistence-модель и DbContext владельца. Сейчас DbContext есть у HistoricalRates и Positions.
2. Создайте миграцию в `Persistence/Migrations` этого модуля, указав проект `src/Modules/<Module>/FundingMonitor.<Module>.csproj` и нужный `--context`; startup project — `src/FundingMonitor.DatabaseMigrator`.
3. Проверьте SQL, snapshot и integration tests; коммитьте миграцию вместе с моделью.
4. Примените `dotnet run --project src/FundingMonitor.DatabaseMigrator` до запуска ApiHost.
5. Не редактируйте уже применённые миграции и не добавляйте cross-schema queries/FK. CurrentMarketData, ExchangeIntegration, Arbitrage и CoinIcons не имеют схемы в базе.

Границы шести модулей и их вертикальные слайсы описаны в [архитектуре](docs/architecture/index.md) и [ADR 0012](docs/adr/0012-strict-modular-monolith.md).

---

## Testing

Backend использует отдельные модульные unit/integration suites, architecture tests и `ApiHost.IntegrationTests`. Полный прогон: `dotnet test FundingMonitor.sln`; для PostgreSQL Testcontainers нужен работающий Docker. HTTP-тесты используют `WebApplicationFactory<Program>`, подменяя внешние биржи.

Структура тестов повторяет структуру `src`:

- `FundingMonitor.<Модуль>.UnitTests` и `.IntegrationTests` ссылаются только на свой модуль; папки внутри повторяют его срезы (`GetFundingArbitrage`, `CollectHistoricalRates`). Общие примитивы проверяет `FundingMonitor.SharedKernel.UnitTests`.
- `FundingMonitor.ApiHost.IntegrationTests` — то, что видно только на собранном приложении: эндпоинты, OpenAPI, журнал, миграции. Эндпоинту без базы достаточно `OfflineApiFactory`, с базой — `PostgreSqlFixture`.
- `FundingMonitor.ArchitectureTests` — границы проектов. Разрешённые зависимости записаны в одном месте, `ModuleRules.cs`; новый проект в `src` нужно добавить туда, иначе тест упадёт.
- Общие настройки тестовых проектов — в `tests/Directory.Build.props`; он подключает общий `Directory.Build.props`.

Во frontend обязательны `npm run lint`, `npm test`, `npm run test:e2e` и `npm run build`. Добавляйте релевантные тесты вместе с изменением поведения.

Тесты фронтенда (`frontend/FundingMonitor.Web/tests`) лежат так же, как файлы в `src`: `src/features/terminal/terminalModel.ts` проверяет `tests/features/terminal/terminalModel.test.mjs`. Исходники импортируются напрямую (`import … from "../../../src/….ts"`), в том числе файлы, которые импортируют другие: TypeScript для Node подключает `tests/support/typescript.mjs`. Один файл запускается так: `node --import ./tests/support/typescript.mjs --test tests/features/terminal/terminalModel.test.mjs`.

Сценарии в браузере (`frontend/FundingMonitor.Web/e2e`, Playwright) проверяют таблицу, страницу пары, добавление и закрытие позиции. Перед первым запуском один раз скачайте браузер: `npx playwright install chromium`. Команда `npm run test:e2e` сама собирает фронтенд и отдаёт его на порту 4300; запущенные API и `npm run dev` ей не нужны и не мешают.

- Все ответы API подменяет `e2e/fakeApi.ts`, поэтому сценарии не зависят от рынка и не пишут в базу. Запрос, которого он не знает, — ошибка теста: добавьте ответ туда.
- Котировки в `e2e/marketData.ts` круглые, а время остановлено, чтобы ожидаемые числа можно было посчитать вручную. Типы взяты из `src/types/generated/api.ts`: после изменения DTO расхождение покажет `npm run build`.
- Расчёты подробно проверяйте в `tests`; в браузере — только то, что пользователь видит и нажимает.
- Снимки экрана упавших тестов лежат в `node_modules/.tmp/e2e-results`.

---

## Reporting Issues

### Bug Report

Шаблон:
```
**Описание**: Чёткое описание бага
**Шаги воспроизведения**:
1. ...
2. ...
**Ожидаемое поведение**: ...
**Фактическое поведение**: ...
**Логи/скриншоты**: ...
**Окружение**: OS, .NET version, Node version, Docker version
```

### Feature Request

```
**Проблема**: Какую проблему решает?
**Предлагаемое решение**: Как видите реализацию?
**Альтернативы**: Что ещё рассматривали?
**Дополнительно**: Скриншоты, макеты, ссылки
```

---

## Security

Об уязвимостях сообщайте владельцу репозитория **приватно** — не создавайте публичный Issue.

---

## Code of Conduct

- Будьте уважительны и конструктивны
- Недопустимо: оскорбления, травля, дискриминация
- Фокус на коде и идеях, не на личности

---

## Contacts

- Issues: GitHub Issues
- Discussions: GitHub Discussions (если включено)
