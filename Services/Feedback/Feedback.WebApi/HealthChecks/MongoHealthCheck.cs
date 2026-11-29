using Feedback.Infrastructure.Persistence;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Feedback.WebApi.HealthChecks;

/// <summary>Легка перевірка MongoDB: команда ping. Статус збою задає реєстрація.</summary>
public sealed class MongoHealthCheck(MongoDbContext context) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext healthContext, CancellationToken ct = default)
    {
        try
        {
            await context.Database.RunCommandAsync(
                new BsonDocumentCommand<BsonDocument>(new BsonDocument("ping", 1)), cancellationToken: ct);
            return HealthCheckResult.Healthy("MongoDB responded to ping");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new HealthCheckResult(healthContext.Registration.FailureStatus, "MongoDB is unavailable", ex);
        }
    }
}
