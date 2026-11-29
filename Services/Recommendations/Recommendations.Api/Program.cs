using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Recommendations.Api.Auth;
using Recommendations.Api.GrpcServices;
using Recommendations.Api.HealthChecks;
using Recommendations.Api.IntegrationEvents;
using Recommendations.Api.Metrics;
using Recommendations.Api.Infrastructure;
using Recommendations.Bll.Generation;
using Recommendations.Bll.Mapping;
using Recommendations.Bll.Services;
using Recommendations.Bll.Weather;
using Recommendations.Dal;
using Recommendations.Dal.Interfaces;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();   // Лаб. 05: Serilog, OpenTelemetry, health checks, service discovery, CorrelationId

// JWT authentication for Wearcast. Development signing key is stored in appsettings.Development.json.
var jwtSection = builder.Configuration.GetSection("Jwt");
var jwt = jwtSection.Get<JwtOptions>() ?? new JwtOptions();
builder.Services.Configure<JwtOptions>(jwtSection);
builder.Services.AddScoped<AuthService>();
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });
builder.Services.AddAuthorization();

// ---- Підключення до БД: з appsettings.json, перевизначається змінною оточення ConnectionStrings__RecommendationsDb
//      (саме так передає рядок підключення .NET Aspire, коли ім'я ресурсу в AppHost збігається з цим) ----
var connectionString = builder.Configuration.GetConnectionString("RecommendationsDb")
    ?? throw new InvalidOperationException("Connection string 'RecommendationsDb' is missing");

// ---- DAL: Unit of Work (Scoped: один екземпляр і одне з'єднання на HTTP-запит) ----
builder.Services.AddScoped<IUnitOfWork>(_ => new UnitOfWork(connectionString));

// ---- BLL: сервіси, генератор образів ----
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IWardrobeService, WardrobeService>();
builder.Services.AddScoped<IRecommendationService, RecommendationService>();
builder.Services.AddScoped<IOutfitService, OutfitService>();
builder.Services.AddSingleton<IOutfitGenerator, OutfitGenerator>();

// ---- Погода: реальний прогноз Open-Meteo або Fake (Weather:Provider = Fake) для демо без інтернету ----
if (string.Equals(builder.Configuration["Weather:Provider"], "Fake", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<IWeatherProvider, FakeWeatherProvider>();
}
else
{
    builder.Services.AddHttpClient<IWeatherProvider, OpenMeteoWeatherProvider>(client =>
    {
        client.BaseAddress = new Uri("https://api.open-meteo.com/");
        client.Timeout = TimeSpan.FromSeconds(10);
    });
}

// ---- AutoMapper: профілі зібрані в BLL ----
builder.Services.AddAutoMapper(cfg =>
{
    cfg.LicenseKey = builder.Configuration["AutoMapper:LicenseKey"];
    cfg.AddProfile<MappingProfile>();
});

builder.Services.AddRecommendationsGrpc();   // Лаб. 06
builder.AddRecommendationsIntegrationEvents();   // Лаб. 08: RabbitMQ, consumer WardrobeItemChanged, publisher UserDisplayNameChanged
builder.AddRecommendationsMetrics();         // Лаб. 07: бізнес-метрики
builder.AddRecommendationsHealthChecks();    // Лаб. 07: SQL Server + gRPC Health Checking Protocol

// ---- Web API: тонкі контролери; помилки у форматі ProblemDetails (RFC 9457) ----
builder.Services.AddControllers(o => o.Filters.Add<MetricsActionFilter>());   // Лаб. 07: тривалість операцій
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ctx =>
{
    ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier;
    if (ctx.HttpContext.Items.TryGetValue(CorrelationIdMiddleware.HeaderName, out var correlationId))
        ctx.ProblemDetails.Extensions["correlationId"] = correlationId;
});
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

// ---- OpenAPI / Swagger ----
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();
app.MapDefaultEndpoints();      // Лаб. 05: /health і /alive

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();   // винятки -> ProblemDetails (DomainExceptionHandler)
app.UseStatusCodePages();    // порожні 404/405 тощо -> ProblemDetails
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapRecommendationsGrpc();   // Лаб. 06: gRPC-ендпоінти
app.MapGrpcHealthChecksService();   // Лаб. 07: grpc.health.v1.Health

// Add the authentication columns/table automatically to the existing Recommendations database.
await AuthDatabaseInitializer.InitializeAsync(connectionString);
app.Run();

// потрібно для інтеграційних тестів (WebApplicationFactory<Program>)
public partial class Program { }
