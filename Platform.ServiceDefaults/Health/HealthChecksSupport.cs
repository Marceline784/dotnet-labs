using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace Platform.ServiceDefaults.Health;

/// <summary>Теги перевірок: за ними /health/live, /health/ready і /health/startup відбирають свої перевірки (Лаб. 07).</summary>
public static class HealthTags
{
    public const string Live = "live";
    public const string Ready = "ready";
    public const string Startup = "startup";
    /// <summary>Критичні залежності сервісу (база даних): за ними формується стандартний gRPC Health Checking Protocol.</summary>
    public const string Critical = "critical";
}

/// <summary>JSON-відповідь health check: загальний статус і деталі кожної перевірки.</summary>
public static class HealthResponseWriter
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        // деталі винятків (рядки підключення, імена хостів) показуються лише в Development
        var showErrors = context.RequestServices.GetService<IHostEnvironment>()?.IsDevelopment() == true;
        var body = new
        {
            status = report.Status.ToString(),
            totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 1),
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                durationMs = Math.Round(e.Value.Duration.TotalMilliseconds, 1),
                description = e.Value.Description,
                tags = e.Value.Tags,
                error = showErrors ? e.Value.Exception?.Message : null
            })
        };
        return context.Response.WriteAsync(JsonSerializer.Serialize(body, Options));
    }
}

/// <summary>Startup probe: стає Healthy, коли застосунок завершив запуск (для сервісів із повільним стартом: міграції, сідінг).</summary>
public sealed class StartupHealthCheck : IHealthCheck
{
    private volatile bool _started;
    public void MarkStarted() => _started = true;

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
        => Task.FromResult(_started ? HealthCheckResult.Healthy("started") : HealthCheckResult.Unhealthy("starting"));
}

internal sealed class StartupHealthMarker(StartupHealthCheck check, IHostApplicationLifetime lifetime) : IHostedService
{
    public Task StartAsync(CancellationToken ct)
    {
        lifetime.ApplicationStarted.Register(check.MarkStarted);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}

/// <summary>
/// Health check Redis через той самий IDistributedCache, яким користується сервіс (один виклик GET неіснуючого ключа).
/// Статус збою береться з реєстрації: для кешу це Degraded, бо кеш необов'язковий (graceful degradation, Лаб. 07).
/// </summary>
public sealed class RedisCacheHealthCheck(IDistributedCache cache) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            await cache.GetAsync("health:ping", cts.Token);
            return HealthCheckResult.Healthy("Redis responded");
        }
        catch (Exception ex)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "Redis is unavailable", ex);
        }
    }
}
