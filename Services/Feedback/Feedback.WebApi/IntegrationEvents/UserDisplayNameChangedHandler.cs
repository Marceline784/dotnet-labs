using Feedback.Infrastructure.Persistence;
using MongoDB.Bson;
using MongoDB.Driver;
using Platform.EventBus;

namespace Feedback.WebApi.IntegrationEvents;

/// <summary>
/// Оновлює копію author.displayName / createdBy.displayName у відгуках, обговореннях і повідомленнях (політика з Лаб. 01:
/// копія для читання, власник даних Users у Рекомендаціях). Знімки itemSnapshot[] і коментарі НЕ змінюються.
///
/// Ідемпотентність у MongoDB без транзакцій (контейнер без replica set):
///  1) processedEvents: якщо EventId уже записано, обробка пропускається (дублікат);
///  2) userNameVersions: оновлення виконується лише для події, не старшої за останню застосовану (out-of-order);
///  3) $set displayName є природно ідемпотентним, тому повторне застосування після збою між кроками 3 і 4 безпечне;
///  4) EventId записується як оброблений ПІСЛЯ застосування змін.
/// </summary>
public sealed class UserDisplayNameChangedHandler(MongoDbContext db, ILogger<UserDisplayNameChangedHandler> logger)
    : IIntegrationEventHandler<UserDisplayNameChangedEvent>
{
    public async Task HandleAsync(UserDisplayNameChangedEvent e, CancellationToken ct)
    {
        var processed = db.Database.GetCollection<BsonDocument>("processedEvents");
        var eventKey = e.EventId.ToString();

        if (await processed.Find(Builders<BsonDocument>.Filter.Eq("_id", eventKey)).AnyAsync(ct))
        {
            logger.LogInformation("Duplicate event {EventId} skipped (user {UserId})", e.EventId, e.UserId);
            return;
        }

        if (!await TryRegisterVersionAsync(e, ct))
        {
            logger.LogWarning("Stale event {EventId} for user {UserId} ignored: a newer name was already applied",
                e.EventId, e.UserId);
        }
        else
        {
            var name = e.NewDisplayName.Trim();
            if (name.Length == 0) throw new PermanentFailureException($"Event {e.EventId} has an empty display name");

            var feedback = await UpdateAsync("outfitFeedback", "author", e.UserId, name, ct);
            var discussions = await UpdateAsync("discussions", "createdBy", e.UserId, name, ct);
            var messages = await UpdateAsync("discussionMessages", "author", e.UserId, name, ct);

            logger.LogInformation(
                "Display name of user {UserId} updated to {DisplayName}: feedback {FeedbackCount}, discussions {DiscussionsCount}, messages {MessagesCount}",
                e.UserId, name, feedback, discussions, messages);
        }

        try
        {
            await processed.InsertOneAsync(new BsonDocument
            {
                ["_id"] = eventKey,
                ["type"] = nameof(UserDisplayNameChangedEvent),
                ["processedAt"] = new BsonDateTime(DateTime.UtcNow)
            }, cancellationToken: ct);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            // той самий EventId обробив інший екземпляр одночасно: наслідок той самий
        }
    }

    /// <summary>true: подія не старша за останню застосовану. Upsert із умовою спрацьовує DuplicateKey, якщо збережена версія новіша.</summary>
    private async Task<bool> TryRegisterVersionAsync(UserDisplayNameChangedEvent e, CancellationToken ct)
    {
        var versions = db.Database.GetCollection<BsonDocument>("userNameVersions");
        var occurredAt = new BsonDateTime(e.OccurredAt.ToUniversalTime());
        var filter = Builders<BsonDocument>.Filter.And(
            Builders<BsonDocument>.Filter.Eq("_id", new BsonInt64(e.UserId)),
            Builders<BsonDocument>.Filter.Lte("occurredAt", occurredAt));
        var update = Builders<BsonDocument>.Update
            .Set("occurredAt", occurredAt)
            .Set("displayName", e.NewDisplayName);
        try
        {
            await versions.UpdateOneAsync(filter, update, new UpdateOptions { IsUpsert = true }, ct);
            return true;
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    private async Task<long> UpdateAsync(string collection, string field, long userId, string name, CancellationToken ct)
    {
        var result = await db.Database.GetCollection<BsonDocument>(collection).UpdateManyAsync(
            Builders<BsonDocument>.Filter.Eq($"{field}.userId", new BsonInt64(userId)),
            Builders<BsonDocument>.Update.Set($"{field}.displayName", name),
            cancellationToken: ct);
        return result.ModifiedCount;
    }
}
