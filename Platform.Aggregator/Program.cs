using System.Text.Json.Serialization;
using Platform.Aggregator.Caching;
using Platform.Aggregator.Clients;
using Platform.Aggregator.HealthChecks;
using Platform.Aggregator.Resilience;
using Platform.Aggregator.Security;
using Platform.Aggregator.Services;
using Wearcast.Contracts.Feedback;
using Wearcast.Contracts.Recommendations;
using Wearcast.Contracts.Wardrobe;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();   // Serilog, OpenTelemetry, CorrelationId, service discovery
builder.AddWearcastAuthentication();   // Лаб. 09: перевірка токенів клієнтів Gateway

// ---- Лаб. 09: Client Credentials: токен сервісу для gRPC-викликів до мікросервісів ----
builder.Services.AddHttpClient("identity-token");
builder.Services.AddTransient<ClientCredentialsTokenHandler>();

// ---- Лаб. 06: gRPC-клієнти замість HttpClient. Адреса = логічне ім'я ресурсу AppHost (service discovery, https для HTTP/2);
//      resilience і CorrelationIdHandler з ServiceDefaults діють і тут (клієнти створює та сама фабрика HttpClient) ----
// ---- Лаб. 07: політики resilience за критичністю сервісу (ResiliencePolicies.cs); стандартний обробник з ServiceDefaults
//      замінюється, а не нашаровується; retry за gRPC-статусами налаштовується на каналі ----
builder.Services.AddGrpcClient<RecommendationsService.RecommendationsServiceClient>(o => o.Address = new Uri("https://recommendations-api"))
    .AddWearcastResilience("recommendations-api", ResilienceProfiles.Critical)
    .AddHttpMessageHandler<ClientCredentialsTokenHandler>();
builder.Services.AddGrpcClient<WardrobeService.WardrobeServiceClient>(o => o.Address = new Uri("https://wardrobe-api"))
    .AddWearcastResilience("wardrobe-api", ResilienceProfiles.Critical)
    .AddHttpMessageHandler<ClientCredentialsTokenHandler>();
builder.Services.AddGrpcClient<FeedbackService.FeedbackServiceClient>(o => o.Address = new Uri("https://feedback-api"))
    .AddWearcastResilience("feedback-api", ResilienceProfiles.NonCritical)
    .AddHttpMessageHandler<ClientCredentialsTokenHandler>();
builder.Services.AddScoped<RecommendationsClient>();
builder.Services.AddScoped<WardrobeClient>();
builder.Services.AddScoped<FeedbackClient>();

// ---- Redis: кеш агрегованих відповідей (TTL 30 с) ----
builder.AddRedisDistributedCache("redis", s => s.DisableHealthChecks = true);   // власний health check (Degraded): HealthChecks/
builder.AddAggregatorHealthChecks();   // Лаб. 07: gRPC-залежності + Redis
builder.Services.AddSingleton<AggregatorMetrics>();
builder.Services.AddScoped<RecommendationCardService>();

// ---- Web API: camelCase, null-значення не серіалізуються ----
builder.Services.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull);
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ctx =>
{
    ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier;
    var correlationId = ctx.HttpContext.Request.Headers["X-Correlation-Id"].ToString();
    if (!string.IsNullOrEmpty(correlationId))
        ctx.ProblemDetails.Extensions["correlationId"] = correlationId;
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();
ResilienceLog.Logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Wearcast.Resilience");
app.MapDefaultEndpoints();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.Run();
