using Grpc.Core;
using Grpc.Net.Client.Configuration;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace Platform.Aggregator.Resilience;

/// <summary>Профіль resilience для одного клієнта Aggregator. Обґрунтування значень: README.md і docs/lab07-resilience.md.</summary>
public sealed record ResilienceProfile(
    string Name,
    int HttpRetries, TimeSpan RetryDelay,
    TimeSpan AttemptTimeout, TimeSpan TotalTimeout,
    double FailureRatio, int MinimumThroughput, TimeSpan SamplingDuration, TimeSpan BreakDuration,
    int GrpcMaxAttempts, TimeSpan GrpcInitialBackoff, TimeSpan GrpcMaxBackoff);

public static class ResilienceProfiles
{
    /// <summary>
    /// Критичні сервіси (recommendations-api, wardrobe-api): без них картку не зібрати. Більше повторів, чутливіший circuit breaker.
    /// SamplingDuration (20 с) ≥ 2 × AttemptTimeout (5 с): інакше валідація налаштувань не пропустить запуск.
    /// </summary>
    public static readonly ResilienceProfile Critical = new("critical",
        HttpRetries: 4, RetryDelay: TimeSpan.FromMilliseconds(300),
        AttemptTimeout: TimeSpan.FromSeconds(5), TotalTimeout: TimeSpan.FromSeconds(30),
        FailureRatio: 0.3, MinimumThroughput: 5, SamplingDuration: TimeSpan.FromSeconds(20), BreakDuration: TimeSpan.FromSeconds(10),
        GrpcMaxAttempts: 4, GrpcInitialBackoff: TimeSpan.FromMilliseconds(300), GrpcMaxBackoff: TimeSpan.FromSeconds(3));

    /// <summary>
    /// Некритичні сервіси (feedback-api): Aggregator повертає часткову відповідь і без них. Швидко здатися: 1 повтор,
    /// короткі таймаути, вища толерантність до збоїв (0.7).
    /// </summary>
    public static readonly ResilienceProfile NonCritical = new("non-critical",
        HttpRetries: 1, RetryDelay: TimeSpan.FromMilliseconds(200),
        AttemptTimeout: TimeSpan.FromSeconds(2), TotalTimeout: TimeSpan.FromSeconds(5),
        FailureRatio: 0.7, MinimumThroughput: 5, SamplingDuration: TimeSpan.FromSeconds(10), BreakDuration: TimeSpan.FromSeconds(15),
        GrpcMaxAttempts: 2, GrpcInitialBackoff: TimeSpan.FromMilliseconds(200), GrpcMaxBackoff: TimeSpan.FromSeconds(1));
}

/// <summary>Логер для callback-ів Polly: Polly-опції створюються до побудови застосунку, тому логер підставляється після Build().</summary>
public static class ResilienceLog
{
    public static ILogger? Logger { get; set; }
}

public static class ResilienceExtensions
{
    /// <summary>
    /// Замінює стандартний обробник із ServiceDefaults на власний (RemoveAllResilienceHandlers, а потім один AddStandardResilienceHandler:
    /// обробники не нашаровуються) і додає retry-політику gRPC-каналу за gRPC-статусами.
    /// HTTP-рівень (Polly) ловить мережеві збої, 5xx і таймаути; gRPC-статуси Unavailable/ResourceExhausted приходять у трейлерах
    /// з HTTP 200, тому їх повторює вбудована retry-політика каналу.
    /// Повтори безпечні: усі виклики Aggregator лише читають (ідемпотентні). У gRPC усі виклики це POST, тому
    /// Retry.DisableForUnsafeHttpMethods() тут не застосовується: він вимкнув би повтори для всіх gRPC-викликів.
    /// </summary>
    public static IHttpClientBuilder AddWearcastResilience(this IHttpClientBuilder builder, string clientName, ResilienceProfile p)
    {
        builder.ConfigureChannel(channel => channel.ServiceConfig = new ServiceConfig
        {
            MethodConfigs =
            {
                new MethodConfig
                {
                    Names = { MethodName.Default },
                    RetryPolicy = new RetryPolicy
                    {
                        MaxAttempts = p.GrpcMaxAttempts,
                        InitialBackoff = p.GrpcInitialBackoff,
                        MaxBackoff = p.GrpcMaxBackoff,
                        BackoffMultiplier = 2,
                        RetryableStatusCodes = { StatusCode.Unavailable, StatusCode.ResourceExhausted }
                    }
                }
            }
        });

        builder.RemoveAllResilienceHandlers();
        builder.AddStandardResilienceHandler(o =>
        {
            o.Retry.MaxRetryAttempts = p.HttpRetries;
            o.Retry.Delay = p.RetryDelay;
            o.Retry.BackoffType = DelayBackoffType.Exponential;
            o.Retry.UseJitter = true;
            o.Retry.OnRetry = args =>
            {
                ResilienceLog.Logger?.LogWarning(
                    "Retry {Attempt} for {Client} in {Delay} ms, reason {Reason}",
                    args.AttemptNumber + 1, clientName, args.RetryDelay.TotalMilliseconds,
                    args.Outcome.Exception?.GetType().Name ?? args.Outcome.Result?.StatusCode.ToString());
                return ValueTask.CompletedTask;
            };

            o.AttemptTimeout.Timeout = p.AttemptTimeout;
            o.TotalRequestTimeout.Timeout = p.TotalTimeout;

            o.CircuitBreaker.FailureRatio = p.FailureRatio;
            o.CircuitBreaker.MinimumThroughput = p.MinimumThroughput;   // навчальний стенд: мало запитів
            o.CircuitBreaker.SamplingDuration = p.SamplingDuration;
            o.CircuitBreaker.BreakDuration = p.BreakDuration;
            o.CircuitBreaker.OnOpened = args =>
            {
                ResilienceLog.Logger?.LogError(
                    "Circuit OPENED for {Client}: calls are rejected for {BreakSeconds} s, reason {Reason}",
                    clientName, args.BreakDuration.TotalSeconds,
                    args.Outcome.Exception?.GetType().Name ?? args.Outcome.Result?.StatusCode.ToString());
                return ValueTask.CompletedTask;
            };
            o.CircuitBreaker.OnHalfOpened = _ =>
            {
                ResilienceLog.Logger?.LogInformation("Circuit HALF-OPEN for {Client}: trial request", clientName);
                return ValueTask.CompletedTask;
            };
            o.CircuitBreaker.OnClosed = _ =>
            {
                ResilienceLog.Logger?.LogInformation("Circuit CLOSED for {Client}: service recovered", clientName);
                return ValueTask.CompletedTask;
            };
        });
        return builder;
    }
}
