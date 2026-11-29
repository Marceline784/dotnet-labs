using Microsoft.AspNetCore.Http;
using Platform.EventBus;
using Wardrobe.Bll.Caching;
using Wardrobe.Bll.Common;
using Wardrobe.Bll.Dtos;
using Wardrobe.Bll.Services;

namespace Wardrobe.Api.IntegrationEvents;

/// <summary>
/// Декоратор над CachedWardrobeItemService (Лаб. 03 і 06): після УСПІШНОГО збереження зміни публікує WardrobeItemChangedEvent.
/// Якщо операція в БД не вдалась, виняток виходить із inner і подія не публікується.
/// Контролери й gRPC-сервіс працюють з IWardrobeItemService, тому подія публікується для обох протоколів.
/// Збій самої публікації логується, але не скасовує вже збережену зміну (гарантію доставки дав би Transactional Outbox).
/// </summary>
public sealed class EventPublishingWardrobeItemService(
    CachedWardrobeItemService inner,
    IEventPublisher publisher,
    IHttpContextAccessor accessor,
    ILogger<EventPublishingWardrobeItemService> logger) : IWardrobeItemService
{
    // ---------- читання: без змін ----------

    public Task<PagedResult<WardrobeItemListDto>> GetListAsync(WardrobeItemQuery query, CancellationToken ct = default)
        => inner.GetListAsync(query, ct);

    public Task<WardrobeItemDetailsDto> GetByIdAsync(long id, CancellationToken ct = default)
        => inner.GetByIdAsync(id, ct);

    public Task<IReadOnlyList<WardrobeItemListDto>> GetInLaundryAsync(long ownerUserId, CancellationToken ct = default)
        => inner.GetInLaundryAsync(ownerUserId, ct);

    public Task<IReadOnlyList<WardrobeItemListDto>> GetRecentlyAddedAsync(string categoryName, int days, CancellationToken ct = default)
        => inner.GetRecentlyAddedAsync(categoryName, days, ct);

    // ---------- категорії не входять до копії: події не потрібні ----------

    public Task<WardrobeItemDetailsDto> AddToCategoryAsync(long id, AddToCategoryDto input, CancellationToken ct = default)
        => inner.AddToCategoryAsync(id, input, ct);

    public Task RemoveFromCategoryAsync(long id, long categoryId, CancellationToken ct = default)
        => inner.RemoveFromCategoryAsync(id, categoryId, ct);

    // ---------- запис: збереження, а потім подія ----------

    public async Task<WardrobeItemDetailsDto> CreateAsync(CreateWardrobeItemDto input, CancellationToken ct = default)
    {
        var result = await inner.CreateAsync(input, ct);
        await PublishAsync(result, isDeleted: false, ct);
        return result;
    }

    public async Task<WardrobeItemDetailsDto> UpdateAsync(long id, UpdateWardrobeItemDto input, CancellationToken ct = default)
    {
        var result = await inner.UpdateAsync(id, input, ct);
        await PublishAsync(result, isDeleted: false, ct);
        return result;
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        var before = await inner.GetByIdAsync(id, ct);   // після видалення дані вже недоступні
        await inner.DeleteAsync(id, ct);
        await PublishAsync(before, isDeleted: true, ct);
    }

    public async Task<WardrobeItemDetailsDto> MarkInLaundryAsync(long id, CancellationToken ct = default)
    {
        var result = await inner.MarkInLaundryAsync(id, ct);
        await PublishAsync(result, isDeleted: false, ct);
        return result;
    }

    public async Task<WardrobeItemDetailsDto> ReturnFromLaundryAsync(long id, CancellationToken ct = default)
    {
        var result = await inner.ReturnFromLaundryAsync(id, ct);
        await PublishAsync(result, isDeleted: false, ct);
        return result;
    }

    public async Task<ItemDetailDto> SetDetailAsync(long id, ItemDetailInputDto input, CancellationToken ct = default)
    {
        var result = await inner.SetDetailAsync(id, input, ct);
        await PublishCurrentAsync(id, ct);
        return result;
    }

    public async Task<ItemImageDto> AddImageAsync(long id, AddImageDto input, CancellationToken ct = default)
    {
        var result = await inner.AddImageAsync(id, input, ct);
        await PublishCurrentAsync(id, ct);
        return result;
    }

    public async Task SetPrimaryImageAsync(long id, long imageId, CancellationToken ct = default)
    {
        await inner.SetPrimaryImageAsync(id, imageId, ct);
        await PublishCurrentAsync(id, ct);
    }

    public async Task RemoveImageAsync(long id, long imageId, CancellationToken ct = default)
    {
        await inner.RemoveImageAsync(id, imageId, ct);
        await PublishCurrentAsync(id, ct);
    }

    // ---------- публікація ----------

    private async Task PublishCurrentAsync(long id, CancellationToken ct)
        => await PublishAsync(await inner.GetByIdAsync(id, ct), isDeleted: false, ct);

    private async Task PublishAsync(WardrobeItemDetailsDto item, bool isDeleted, CancellationToken ct)
    {
        // копія в Рекомендаціях вимагає теплоти й діапазону температур (ItemDetails): без них речі там ще немає що оновлювати
        if (item.Detail is null)
        {
            logger.LogInformation("Item {ItemId} has no detail yet, WardrobeItemChangedEvent skipped", item.Id);
            return;
        }

        var primaryImage = item.Images.FirstOrDefault(i => i.IsPrimary) ?? item.Images.FirstOrDefault();
        var @event = new WardrobeItemChangedEvent(
            item.Id, item.OwnerUserId, item.Name, item.Slot, item.Layer,
            item.Detail.Warmth, item.Detail.MinTemp, item.Detail.MaxTemp, item.Detail.WaterResistance,
            item.IsAvailable, primaryImage?.Url, isDeleted)
        {
            CorrelationId = accessor.HttpContext?.Request.Headers["X-Correlation-Id"].FirstOrDefault()
        };

        try
        {
            await publisher.PublishAsync(@event, WardrobeEventNames.Exchange, WardrobeEventNames.ItemChanged, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex,
                "Item {ItemId} was saved, but {EventType} {EventId} was NOT published: the copy in recommendations-api stays stale until the next change",
                item.Id, nameof(WardrobeItemChangedEvent), @event.EventId);
        }
    }
}
