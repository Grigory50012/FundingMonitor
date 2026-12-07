# ADR 0008: Frontend — React 19 + TypeScript + Vite + Tailwind CSS

**Статус**: Принято  
**Дата**: 2026-06-14

> Обновление 2026-12-07: стек (React, TypeScript, Vite, Tailwind) актуален, но часть деталей ниже устарела. TanStack Query уже используется (`QueryClientProvider` в `app`, `useQuery` в арбитраже и истории), папки `features/exchange-health` нет, у Axios-клиента нет интерцепторов. Текущее устройство — в [компонентах frontend](../frontend/components/index.md).

## Контекст

Нужен современный, быстрый, типизированный фронтенд для дашборда мониторинга:
- Таблицы текущих ставок (сортировка, фильтрация)
- Графики истории (Recharts)
- Арбитражная таблица
- Реальное время (обновление по кнопке и при смене фильтров)
- Адаптивность, тёмная тема

## Решение

**Стек**:
| Инструмент | Версия | Назначение |
|------------|--------|------------|
| React | 19.1 | UI библиотека |
| TypeScript | 5.8 | Статическая типизация |
| Vite | 7.1 | Dev server + bundler |
| Tailwind CSS | 4.2 | Utility-first стили |
| Axios | 1.13 | HTTP клиент с интерцепторами |
| Recharts | 3.8 | Графики (SVG, declarative) |
| ESLint | 9.x | Линтинг |

**Архитектура**:
```
frontend/FundingMonitor.Web/src/
├── app/providers/    # Application-level providers
├── entities/         # UI domain constants and badges
├── features/         # Feature-owned API, hooks, components and models
│   ├── current-rates
│   ├── historical-rates
│   ├── arbitrage
│   ├── exchange-health
│   └── filters
├── shared/           # Axios client, error helper, shared hooks/UI/lib
├── types/            # Generated API DTO и ручные frontend-only типы
├── config/           # Константы (storage keys)
├── widgets/dashboard # Cross-feature dashboard composition
└── main.tsx          # Entry point
```

**State management**: React Query / TanStack Query НЕ используется — данные загружаются через feature-owned `useEffect` hooks при изменении параметров. Фильтры кэшируются в `localStorage`. Feature internals не импортируют друг друга; cross-feature composition разрешена только в `widgets` и `app`. Автоматический поллинг планируется.

## Последствия

✅ **Плюсы**:
- Vite: мгновенный HMR, быстрая сборка
- TypeScript: DTO генерируются из OpenAPI через `openapi-typescript`; Axios-клиент остаётся ручным
- Tailwind: быстрое UI, тёмная тема через CSS переменные
- Recharts: декларативные графики, легкая кастомизация
- Нет Redux/Zustand — простота, меньше зависимостей

❌ **Минусы**:
- Для обновления generated DTO backend должен быть запущен локально; `npm run generate:api-types` читает встроенную OpenAPI schema из `/openapi/v1.json`
- Нет серверного стейт-менеджмента (кэш, дедуп, рефетч) — при росте добавим TanStack Query
- Нет Storybook — компоненты документируются только в коде

## Альтернативы

| Вариант | Причина отказа |
|---------|----------------|
| Next.js | SSR не нужен (дашборд за авторизацией, реальное время), лишняя сложность |
| Vue 3 + Vite | Команда знает React лучше |
| SvelteKit | Меньше экосистема, риск найма |
| Remix | Overkill для SPA дашборда |
| TanStack Query (React Query) | Пока не нужен — загрузка по фильтрам достаточна, кэш не критичен |

## Планы

1. ✅ Добавлен types-only codegen через `openapi-typescript`; генерация API-клиента намеренно не используется
2. Внедрить TanStack Query при усложнении данных
3. Добавить Storybook для каталога компонентов
4. E2E тесты (Playwright)

## Связанные решения

- [ADR 0009: встроенный OpenAPI и Scalar](0009-built-in-openapi-and-scalar.md)
