# Лаб. 08: асинхронна подієва архітектура (RabbitMQ)

Реалізовано механізм «оновлюється подіями» з таблиці політики дублювання (Лаб. 01, розділ 8). Кожен сервіс лишається власником своїх даних, копії в інших сервісах оновлюються подіями.

## Події

| Подія | Видавець | Споживач | Що відбувається у споживача |
|---|---|---|---|
| `WardrobeItemChangedEvent` (routing key `wardrobe.item.changed`, exchange `wardrobe-events`) | Wardrobe (Гардероб) | Recommendations (Рекомендації) | оновлюється локальна копія `dbo.WardrobeItems` через `usp_UpsertWardrobeItemCopy`; `OutfitItems` (знімок на момент створення образу) не змінюється |
| `UserDisplayNameChangedEvent` (`user.display_name_changed`, exchange `recommendations-events`) | Recommendations | Feedback (Відгуки) | оновлюється `author.displayName` у `outfitFeedback`, `createdBy.displayName` у `discussions`, `author.displayName` у `discussionMessages`; `itemSnapshot[]` і коментарі (знімки) не змінюються |

Усі події успадковують `IntegrationEvent` (`Platform.EventBus`): `EventId` (ідемпотентність), `OccurredAt`, `CorrelationId` (Лаб. 05), `SchemaVersion`. Події незмінні (`record`) і самодостатні.

## Топологія (оголошується в коді при старті споживача)

| Exchange (topic) | Черга | Binding | DLX (fanout) | DLQ |
|---|---|---|---|---|
| `wardrobe-events` | `recommendations.wardrobe-sync` | `wardrobe.item.*` | `wardrobe-events.dlx` | `recommendations.wardrobe-sync.dlq` |
| `recommendations-events` | `feedback.user-sync` | `user.*` | `recommendations-events.dlx` | `feedback.user-sync.dlq` |

Черги durable, повідомлення persistent, дані брокера лежать у volume. Management UI: `http://localhost:15672`; користувач `guest`, пароль із секрету `Parameters:rabbit-password` (точні значення видно в Dashboard, у змінних оточення ресурсу `messaging`).

## Надійність

| Механізм | Реалізація |
|---|---|
| Публікація лише після збереження | декоратор `EventPublishingWardrobeItemService` (Wardrobe) і `UsersController.Rename` (Recommendations) публікують після успішного збереження в БД; publisher confirms; збій публікації логується (повну гарантію дав би Transactional Outbox) |
| Ручне підтвердження | `autoAck: false`, `BasicQos` (prefetch 10), `BasicAckAsync` після успіху |
| Повтори | тимчасовий збій: повторна публікація в чергу зі збільшеним заголовком `x-retry-count`, оригінал підтверджується; максимум 3 спроби, пауза росте |
| DLQ | постійний збій (`JsonException`, невідомий тип, відсутній власник речі, порушення обмежень) або вичерпані спроби: `BasicNackAsync(requeue: false)` -> DLX -> DLQ |
| Ідемпотентність (SQL) | `dbo.ProcessedEvents (EventId PK)`: запис EventId і оновлення копії в одній транзакції |
| Ідемпотентність (MongoDB) | колекція `processedEvents`; оновлення `$set` природно ідемпотентне; версія `userNameVersions` відкидає застарілі події (контейнер без replica set не підтримує транзакції) |
| Out-of-order | SQL: `SourceUpdatedAt` у процедурі; MongoDB: `userNameVersions.occurredAt` |
| Трасування | `traceparent` у заголовках, `ActivitySource` «Platform.Messaging»: HTTP -> publish -> consume -> SQL/Mongo в одному trace |
| Метрики | `eventbus.messages.published`, `eventbus.messages.processed` (`result`: ack/retry/dead_letter), `eventbus.process.duration`, gauge `eventbus.dlq.depth` |

## Сценарії перевірки

1. Перейменувати річ через Gateway: `PUT /api/wardrobe-items/{id}`; за кілька секунд `GET /api/users/{ownerId}/wardrobe` (копія в Рекомендаціях) показує нову назву, образи не змінились.
2. Перейменувати користувача: `PUT /api/users/{id}/display-name`; `GET /api/feedback` показує нове ім'я автора.
3. Дублікат: у Management UI опублікувати в exchange двічі те саме повідомлення з однаковим `message_id` (див. нижче): у логах `Duplicate event ... skipped`.
4. Зупинити `recommendations-api`, змінити кілька речей, запустити: усі події обробляються (черга durable).
5. Некоректний JSON у Management UI (Publish message, properties `type=WardrobeItemChangedEvent`): повідомлення в `recommendations.wardrobe-sync.dlq`.
6. Зупинити SQL Server під час обробки: у логах `retry 1/3`, `2/3`, `3/3`, потім DLQ.

Приклад повідомлення для Management UI (exchange `wardrobe-events`, routing key `wardrobe.item.changed`, properties: `message_id` = GUID, `type` = `WardrobeItemChangedEvent`, `delivery_mode` = 2):

```json
{"eventId":"11111111-1111-1111-1111-111111111111","occurredAt":"2030-01-01T10:00:00Z","correlationId":"manual-test","schemaVersion":1,
 "itemId":1,"ownerUserId":1,"name":"Тестова куртка","slotCode":"Top","layer":"Outer","warmth":4,"minTemp":-5,"maxTemp":10,
 "waterResistance":2,"isAvailable":true,"primaryImageUrl":null,"isDeleted":false}
```
