using Platform.EventBus;

namespace Recommendations.Api.IntegrationEvents;

/// <summary>
/// Користувач змінив відображуване ім'я. Власник даних: Users (Рекомендації). Відгуки оновлюють свою копію
/// author.displayName (політика з Лаб. 01, розділ 8).
/// </summary>
public sealed record UserDisplayNameChangedEvent(long UserId, string OldDisplayName, string NewDisplayName)
    : IntegrationEvent;
