using Platform.EventBus;

namespace Recommendations.Api.IntegrationEvents;

/// <summary>Назви exchange подій Гардероба та Рекомендацій.</summary>
public static class EventNames
{
    public const string WardrobeExchange = "wardrobe-events";
    public const string WardrobeItemBinding = "wardrobe.item.*";
    public const string WardrobeSyncQueue = "recommendations.wardrobe-sync";

    public const string RecommendationsExchange = "recommendations-events";
    public const string UserDisplayNameChanged = "user.display_name_changed";
}

/// <summary>
/// Контракт події Гардероба (JSON-контракт, власна копія споживача: сервіси не мають спільних бібліотек з бізнес-типами).
/// Назва типу збігається з publisher-ом: за нею consumer вибирає обробник.
/// </summary>
public sealed record WardrobeItemChangedEvent(
    long ItemId,
    long OwnerUserId,
    string Name,
    string SlotCode,
    string Layer,
    byte Warmth,
    short MinTemp,
    short MaxTemp,
    byte WaterResistance,
    bool IsAvailable,
    string? PrimaryImageUrl,
    bool IsDeleted) : IntegrationEvent;
