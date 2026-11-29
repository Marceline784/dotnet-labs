# Лаб. 07: резильєнтність, метрики, health checks

## Політики resilience клієнтів Aggregator

Усі клієнти Aggregator створюються фабрикою HttpClient (у т. ч. gRPC), тому стандартний обробник з `ServiceDefaults` діє на всіх. Для кожного клієнта він **замінюється** (`RemoveAllResilienceHandlers` + один `AddStandardResilienceHandler`), тобто обробники не нашаровуються. Код: `Platform.Aggregator/Resilience/ResiliencePolicies.cs`.

| Параметр | recommendations-api (критичний) | wardrobe-api (критичний) | feedback-api (некритичний) | Обґрунтування |
|---|---|---|---|---|
| HTTP retry | 4, 300 мс, exponential + jitter | 4, 300 мс, exponential + jitter | 1, 200 мс | Усі виклики лише читають (ідемпотентні). Без рекомендації й речей картку не зібрати, відгуки необов'язкові |
| Таймаут спроби | 5 с | 5 с | 2 с | Для відгуків швидко здатися й повернути часткову відповідь |
| Загальний таймаут | 30 с | 30 с | 5 с | ≥ спроби × кількість + затримки між ними |
| Circuit breaker: FailureRatio | 0.3 | 0.3 | 0.7 | Критичні: чутливіший; некритичні: вища толерантність |
| MinimumThroughput | 5 | 5 | 5 | Навчальний стенд має малий трафік (стандарт: 100) |
| SamplingDuration | 20 с | 20 с | 10 с | ≥ 2 × таймаут спроби (вимога валідації) |
| BreakDuration | 10 с | 10 с | 15 с | Критичним дати швидко повернутись, некритичний не смикати |
| gRPC retry (канал) | 4 спроби, 0.3–3 с | 4 спроби, 0.3–3 с | 2 спроби, 0.2–1 с | Статуси `Unavailable`, `ResourceExhausted` приходять у трейлерах з HTTP 200, HTTP-обробник їх не повторює |

Примітки:
- `Retry.DisableForUnsafeHttpMethods()` не застосовується: у gRPC усі виклики це POST, і опція вимкнула б повтори взагалі. Повтори безпечні, бо Aggregator лише читає.
- `NotFound` не повторюється (не входить у `RetryableStatusCodes`).
- Переходи circuit breaker логуються (`OnOpened` Error, `OnHalfOpened` і `OnClosed` Information), кожен повтор Warning; категорія `Wearcast.Resilience` і `Polly`.

## Метрики

| Сервіс | Meter | Інструменти | Теги |
|---|---|---|---|
| Recommendations | `Wearcast.Recommendations` | `recommendations.created`, `recommendations.outfits.generated`, `outfits.status_changed`, `recommendations.operation.duration` (ms), gauge `recommendations.requests.in_flight` | `outfit.status`, `operation`, `result` |
| Wardrobe | `Wearcast.Wardrobe` | `wardrobe.items.created`, `wardrobe.items.updated`, `wardrobe.items.laundry`, `wardrobe.operation.duration`, gauge `wardrobe.requests.in_flight` | `item.slot`, `direction` (in/out), `operation`, `result` |
| Feedback | `Wearcast.Feedback` | `feedback.created`, `feedback.comments.added`, `feedback.operation.duration`, gauge `feedback.requests.in_flight` | `feeling`, `operation`, `result` |
| Polly | `Polly` | `resilience.polly.strategy.events` (`event.name`), `resilience.polly.strategy.attempt.duration`, `resilience.polly.pipeline.duration` | `pipeline.name` |

Теги мають низьку кардинальність: ідентифікаторів користувачів, речей і запитів у тегах немає. Тривалість записується для всіх виконань, включно з невдалими (`result=failure`).

Нормальні діапазони для моніторингу: `*.operation.duration` p95 < 250 мс; `OnRetry` одиниці за хвилину; `OnCircuitOpened` = 0 у штатному режимі; `cache.hits` ≥ 70 % на повторних читаннях.

## Health checks

| Endpoint | Що перевіряє |
|---|---|
| `/health/live`, `/alive` | лише процес (`self`), без залежностей |
| `/health/ready` | залежності (теги `ready`): SQL Server / MongoDB (Unhealthy → 503), Redis (Degraded → 200), в Aggregator ще gRPC-залежності |
| `/health/startup` | застосунок завершив запуск |
| `/health` | усі перевірки (його використовує `WithHttpHealthCheck` в AppHost) |

Сервіси віддають стандартний gRPC Health Checking Protocol (`grpc.health.v1.Health/Check`) за критичними залежностями (БД); Aggregator перевіряє ним recommendations-api, wardrobe-api (Unhealthy при збої) і feedback-api (Degraded). Статус gRPC-сервісу оновлює publisher health checks (до ~30 с).

## Сценарії перевірки

1. Зупинити `feedback-api` у Dashboard на 5–10 с, кілька разів викликати `GET /api/aggregator/recommendations/{id}/full`: у логах `Retry ...`, відповідь швидко повертається з `warnings`.
2. Серія збоїв: `Circuit OPENED for feedback-api`, наступні виклики відхиляються одразу; після `BreakDuration` `HALF-OPEN`, потім `CLOSED` після запуску сервісу.
3. Зупинити `redis`: `/health/ready` сервісів показує `Degraded`, відповіді продовжують надходити (читання з БД).
4. Зупинити `sql`: `/health/live` дає 200, `/health/ready` дає 503.
5. Створити кілька рекомендацій / речей / відгуків: у Metrics видно лічильники й розподіл `*.operation.duration`.
