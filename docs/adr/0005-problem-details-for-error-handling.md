# ADR 0005: RFC 7807 ProblemDetails для глобальной обработки ошибок

**Статус**: Принято  
**Дата**: 2026-06-14

> Обновление 2026-12-26: вместо собственного `ExceptionHandlingMiddleware` используется стандартный механизм ASP.NET Core — `UseExceptionHandler` и `UnhandledExceptionHandler : IExceptionHandler`. Ответы те же: 500 или 503 с `type`, `title`, `status`, `traceId`. Перехват, проверка начатого ответа и ответ 499 на запрос, от которого клиент отказался (раньше 503), — забота фреймворка. Ошибку по-прежнему один раз записывает `RequestLoggingMiddleware`: он берёт её из `IExceptionHandlerFeature`, а фреймворк не пишет исключения, которые обработчик обработал (поведение .NET 10).
>
> Обновление 2026-12-08: собственная иерархия `ApiProblemDetails` удалена, все ошибки отдаются встроенным `ProblemDetails` ASP.NET Core в одном виде (`type`, `title`, `status`, `traceId`, для 400 — `errors`). Неверные параметры запроса проверяют контроллеры и возвращают `ValidationProblem` с ошибкой под именем параметра (`symbol`, `exchanges`, `minAprPercent`); для этого в SharedKernel есть `Symbol.TryCreate` и `ExchangeId.TryParseList`. Раньше `ArgumentException` из SharedKernel превращался в 400 в middleware, и ошибка приходила под именем аргумента метода (`value`) или под `unknown`. `ExceptionHandlingMiddleware` теперь обрабатывает только непредвиденные исключения (500, без подробностей наружу) и отмену запроса (503); ветки 404, 502 и 504 удалены — HTTP-эндпоинты читают только базу или память процесса, и такие исключения до них не доходят. Фронтенд берёт текст ошибки из `errors`, затем `detail` и `title` (`shared/api/apiErrorModel.ts`); с 2026-12-26 при 5xx и обрыве связи — свой русский текст. Ниже сохранено исходное решение.

## Контекст

Нужно единообразное форматирование ошибок API:
- Валидация входных параметров (400)
- Не найдено (404)
- Внешние API недоступны (503)
- Внутренние ошибки (500)
- Таймауты (504)

ASP.NET Core имеет встроенную поддержку `ProblemDetails` (RFC 7807).

## Решение

Кастомный `ExceptionHandlingMiddleware` + иерархия `ProblemDetails`:

```
ProblemDetails (abstract, RFC 7807)
├── ValidationProblemDetails (400) — ошибки валидации полей
├── NotFoundProblemDetails (404) — ресурс не найден
├── ServiceUnavailableProblemDetails (503) — внешние зависимости недоступны
├── TimeoutProblemDetails (504) — таймаут внешнего API
└── ServerProblemDetails (500) — непредвиденные ошибки
```

Middleware ловит все исключения, мапит на соответствующий `ProblemDetails`, логирует, возвращает JSON.

С 2026-12-07 middleware не перехватывает исключение, если ответ уже начат (заголовки отправлены): статус изменить нельзя, а тело ошибки испортило бы ответ. Сервер обрывает соединение, ошибку записывает `RequestLoggingMiddleware`.

Пример ответа 400:
```json
{
  "type": "https://tools.ietf.org/html/rfc7231#section-6.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": {
    "symbol": ["Symbol is required"]
  }
}
```

## Последствия

✅ **Плюсы**:
- Стандарт RFC 7807 — понятен клиентам, есть библиотеки для парсинга
- Единый формат для всех ошибок
- Swagger/OpenAPI автоматически документирует схемы
- Расширяемо: можно добавить `detail`, `instance`, custom поля

❌ **Минусы**:
- Дополнительный boilerplate (middleware, классы)
- Нужно дисциплинировано кидать правильные исключения

## Альтернативы

| Вариант | Причина отказа |
|---------|----------------|
| Просто `return BadRequest("message")` | Нет структуры, сложно парсить на клиенте, не документируется в Swagger |
| Кастомный `ApiResponse<T>` wrapper | Не стандарт, дублирует HTTP статус коды |
| `Hellang.Middleware.ProblemDetails` (пакет) | Не нужен — встроенная поддержка ASP.NET Core 8+ достаточна |

## Примечание

Для валидации DTO используем `FluentValidation` (если подключим) или ручную проверку в контроллерах с `throw new ArgumentException(...)` — middleware обернёт в `ValidationProblemDetails`.