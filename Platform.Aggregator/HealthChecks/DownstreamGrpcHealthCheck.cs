using Grpc.Core;
using Grpc.Health.V1;
using Grpc.Net.ClientFactory;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Platform.Aggregator.HealthChecks;

/// <summary>
/// Перевіряє сервіс, від якого залежить Aggregator, стандартним gRPC Health Checking Protocol (Health.Check).
/// RpcException перетворюється на статус збою реєстрації: Unhealthy для критичних сервісів, Degraded для некритичних.
/// Перевірка ідемпотентна й без побічних ефектів у сервісі, який перевіряється.
/// </summary>
public sealed class DownstreamGrpcHealthCheck(
    string serviceName, GrpcClientFactory factory, ILogger<DownstreamGrpcHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            var client = factory.CreateClient<Health.HealthClient>(serviceName);
            var reply = await client.CheckAsync(new HealthCheckRequest(),
                deadline: DateTime.UtcNow.AddSeconds(2), cancellationToken: ct);

            return reply.Status == HealthCheckResponse.Types.ServingStatus.Serving
                ? HealthCheckResult.Healthy($"{serviceName} is serving")
                : new HealthCheckResult(context.Registration.FailureStatus, $"{serviceName} status: {reply.Status}");
        }
        catch (RpcException ex)
        {
            logger.LogWarning(ex, "{Service} health check failed: {Status}", serviceName, ex.StatusCode);
            return new HealthCheckResult(context.Registration.FailureStatus, $"{serviceName} is unavailable", ex);
        }
    }
}
