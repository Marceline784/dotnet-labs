using Platform.EventBus;
using Recommendations.Dal.Interfaces;
using Recommendations.Domain.Exceptions;
using Recommendations.Domain.Models;

namespace Recommendations.Api.IntegrationEvents;

/// <summary>
/// Оновлює локальну копію довідника WardrobeItems (політика узгодженості з Лаб. 01: копія для читання).
/// OutfitItems (знімок речі на момент створення образу) НЕ змінюється: історія образу лишається незмінною.
/// Ідемпотентність: EventId записується в dbo.ProcessedEvents В ОДНІЙ ТРАНЗАКЦІЇ з оновленням копії.
/// Застарілі (out-of-order) події ігнорує процедура usp_UpsertWardrobeItemCopy за SourceUpdatedAt.
/// </summary>
public sealed class WardrobeItemChangedHandler(IUnitOfWork uow, ILogger<WardrobeItemChangedHandler> logger)
    : IIntegrationEventHandler<WardrobeItemChangedEvent>
{
    public async Task HandleAsync(WardrobeItemChangedEvent e, CancellationToken ct)
    {
        await uow.BeginTransactionAsync(ct: ct);
        try
        {
            if (!await uow.ProcessedEvents.TryAddAsync(e.EventId, nameof(WardrobeItemChangedEvent), ct))
            {
                logger.LogInformation("Duplicate event {EventId} skipped (item {ItemId})", e.EventId, e.ItemId);
                await uow.RollbackAsync(ct);
                return;
            }

            await uow.WardrobeItems.UpsertCopyAsync(new WardrobeItem
            {
                Id = e.ItemId,
                OwnerUserId = e.OwnerUserId,
                Name = e.Name,
                SlotCode = e.SlotCode,
                Layer = e.Layer,
                Warmth = e.Warmth,
                MinTemp = e.MinTemp,
                MaxTemp = e.MaxTemp,
                WaterResistance = e.WaterResistance,
                IsAvailable = e.IsAvailable,
                PrimaryImageUrl = e.PrimaryImageUrl,
                SourceUpdatedAt = e.OccurredAt
            }, e.IsDeleted, ct);

            await uow.CommitAsync(ct);
            logger.LogInformation(
                "Wardrobe item copy {ItemId} applied from event {EventId}: name {ItemName}, available {IsAvailable}, deleted {IsDeleted}",
                e.ItemId, e.EventId, e.Name, e.IsAvailable, e.IsDeleted);
        }
        catch (DomainException ex)
        {
            // власник не знайдений, порушення обмежень: повтор не допоможе, повідомлення піде в DLQ
            await uow.RollbackAsync(ct);
            throw new PermanentFailureException(
                $"Event {e.EventId} for item {e.ItemId} rejected: {ex.Message}", ex);
        }
        catch
        {
            await uow.RollbackAsync(ct);
            throw;   // тимчасовий збій (БД недоступна, таймаут): consumer повторить
        }
    }
}
