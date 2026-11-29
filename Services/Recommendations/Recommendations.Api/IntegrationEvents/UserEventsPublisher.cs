using Microsoft.AspNetCore.Http;
using Platform.EventBus;

namespace Recommendations.Api.IntegrationEvents;

/// <summary>Публікує події користувачів. Викликається після успішного збереження зміни в БД.</summary>
public sealed class UserEventsPublisher(
    IEventPublisher publisher,
    IHttpContextAccessor accessor,
    ILogger<UserEventsPublisher> logger)
{
    public async Task DisplayNameChangedAsync(long userId, string oldName, string newName, CancellationToken ct)
    {
        var @event = new UserDisplayNameChangedEvent(userId, oldName, newName)
        {
            CorrelationId = accessor.HttpContext?.Request.Headers["X-Correlation-Id"].FirstOrDefault()
        };

        try
        {
            await publisher.PublishAsync(@event, EventNames.RecommendationsExchange, EventNames.UserDisplayNameChanged, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex,
                "User {UserId} was renamed, but {EventType} {EventId} was NOT published: copies in feedback-api stay stale",
                userId, nameof(UserDisplayNameChangedEvent), @event.EventId);
        }
    }
}
