using Platform.EventBus;

namespace Wardrobe.Api.IntegrationEvents;

/// <summary>Назви exchange і routing key подій Гардероба (topic exchange).</summary>
public static class WardrobeEventNames
{
    public const string Exchange = "wardrobe-events";
    public const string ItemChanged = "wardrobe.item.changed";
}

/// <summary>
/// Річ у гардеробі змінилась (створена, змінена, у пранні, видалена). Подія незмінна й самодостатня: містить усі поля
/// локальної копії WardrobeItems у Рекомендаціях (Лаб. 01, розділ 8), тому споживач не звертається до Гардероба по дані.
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
