# ADR 0001: Clean Architecture — разделение на слои Core, Application, Infrastructure, Api

**Статус**: Заменено [ADR 0012](0012-strict-modular-monolith.md)  
**Дата**: 2026-06-14

Ниже сохранена исходная слоистая структура. Сейчас каждый модуль — один проект с вертикальными слайсами и отдельным `*.Contracts`; см. [архитектуру](../architecture/index.md).

## Контекст

Проект требует разделения ответственностей между:
- Доменной логикой (entities, interfaces, events)
- Use cases / бизнес-логикой (services, background services)
- Инфраструктурой (DB, внешние API, queues)
- Presentation layer (API controllers, DTOs)

Нужно обеспечить тестируемость, заменяемость компонентов и независимость домена от фреймворков.

## Решение

Применяем **Clean Architecture** с 4 проектами:

```
src/
├── FundingMonitor.Core          # Domain layer (нет внешних зависимостей)
│   ├── Entities
│   ├── Interfaces (Repositories, Services)
│   └── Events
├── FundingMonitor.Application   # Use Cases / Business Logic
│   ├── Services
│   └── BackgroundServices
├── FundingMonitor.Infrastructure # External concerns
│   ├── Data (EF Core, Repositories)
│   ├── ExchangeClients (Binance, Bybit, OKX)
│   └── Messaging (RabbitMQ)
└── FundingMonitor.Api           # Presentation
    ├── Controllers
    ├── DTOs
    └── Middleware
```

**Правила зависимостей**:
- `Core` — не зависит ни от чего
- `Application` → зависит от `Core`
- `Infrastructure` → зависит от `Core` (реализует интерфейсы)
- `Api` → зависит от `Application`, `Infrastructure`, `Core`

DI настраивается в `Api` через extension methods каждого слоя.

## Последствия

✅ **Плюсы**:
- Домен полностью изолирован, легко тестировать
- Можно заменить БД/очередь/биржи без изменения бизнес-логики
- Чёткое разделение ответственностей
- Подходит для масштабирования команды

❌ **Минусы**:
- Больше boilerplate (интерфейсы, маппинг)
- Начальная сложность для новичков

## Альтернативы

| Вариант | Причина отказа |
|---------|----------------|
| Monolith / Layered (Controller → Service → Repository) | Сильная связанность, сложно тестировать домен |
| Modular Monolith | Преждевременная сложность для текущего размера |
| Vertical Slice Architecture | Не подходит для shared domain (общие сущности ставок) |
