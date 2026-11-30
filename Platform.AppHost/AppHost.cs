using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Platform.AppHost;

var builder = DistributedApplication.CreateBuilder(args);

// ---- Паролі контейнерів: параметри-секрети AppHost (dotnet user-secrets), а не код. Потрібні стабільні паролі,
//      бо дані зберігаються у volume між перезапусками (Лаб. 05). ----
var sqlPassword = builder.AddParameter("sql-password", secret: true);
var mongoPassword = builder.AddParameter("mongo-password", secret: true);

// ---- Один SQL Server у контейнері для SQL-сервісів платформи (потрібен запущений Docker Desktop).
//      У ньому дві ОКРЕМІ бази: кожен сервіс має власну БД, спільних таблиць немає. WithDataVolume: дані переживають перезапуск. ----
var sql = builder.AddSqlServer("sql", sqlPassword).WithDataVolume();

// Сервіс «Рекомендації» (Лаб. 02): ім'я ресурсу збігається з GetConnectionString("RecommendationsDb").
var recommendationsDb = sql.AddDatabase("RecommendationsDb", "OutfitRecommendationsDb");

// Сервіс «Гардероб» (Лаб. 03, EF Core): ім'я ресурсу збігається з GetConnectionString("WardrobeDb").
// Схему створює сам сервіс при старті (міграції EF Core, потім ідемпотентний сідінг): скрипти не потрібні.
var wardrobeDb = sql.AddDatabase("WardrobeDb", "WardrobeEfDb");

// ---- MongoDB у контейнері для сервісу «Відгуки» (Лаб. 04: Clean Architecture + CQRS) ----
// Фіксований порт 27018, щоб не конфліктувати з локальною MongoDB на 27017 і зручно підключатись із Compass.
var mongo = builder.AddMongoDB("mongo", port: 27018, password: mongoPassword).WithDataVolume();

// Ім'я ресурсу «FeedbackDb» збігається з ConnectionStrings:FeedbackDb, який читає Feedback.Infrastructure.
// Індекси й початкові дані сервіс створює сам при старті (IndexCreationService, DataSeedingService).
var feedbackDb = mongo.AddDatabase("FeedbackDb", "outfitFeedbackDb");

// ---- Лаб. 06: Redis (розподілений кеш, L2) з volume: кеш переживає перезапуск ----
var redis = builder.AddRedis("redis").WithDataVolume();

// Контейнер стартує порожнім: для «Рекомендацій» застосовуємо скрипти з Лаб. 01 (db/p1).
// Скрипти ідемпотентні; обробник виконується, коли SQL Server готовий приймати з'єднання.
var scriptsDir = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", "db", "p1"));
builder.Eventing.Subscribe<ResourceReadyEvent>(sql.Resource, async (@event, ct) =>
{
    var logger = @event.Services.GetRequiredService<ILoggerFactory>().CreateLogger("DatabaseInit");
    try
    {
        var connectionString = await sql.Resource.GetConnectionStringAsync(ct)
            ?? throw new InvalidOperationException("SQL Server connection string is not available");

        await DatabaseInitializer.RunAsync(
            connectionString,
            new[]
            {
                Path.Combine(scriptsDir, "schema.sql"),
                Path.Combine(scriptsDir, "procedures.sql"),
                Path.Combine(scriptsDir, "seed.sql")
            },
            logger,
            ct);
    }
    catch (Exception ex)
    {
        // помилка ініціалізації не повинна валити весь AppHost: покажемо її в логах і дашборді
        logger.LogError(ex, "Database initialization failed");
    }
});

// ---- Лаб. 08: RabbitMQ. Пароль задається секретом (стабільний між запусками, бо дані брокера лежать у volume) ----
var rabbitPassword = builder.AddParameter("rabbit-password", secret: true);
var rabbit = builder.AddRabbitMQ("messaging", password: rabbitPassword)
    .WithDataVolume()
    .WithManagementPlugin(port: 15672);

// ---- Лаб. 09: бази Identity (окремі від бізнес-сервісів) на тому самому SQL Server-контейнері ----
var identityDb = sql.AddDatabase("IdentityDb");                 // Auth Service (ASP.NET Identity)
var identityServerDb = sql.AddDatabase("IdentityServerDb");     // Duende IdentityServer: ізоляція безпеки

// ---- Лаб. 09: секрети розробки. Значення за замовчуванням лише для локального стенда, у реальному середовищі
//      перевизначаються: dotnet user-secrets set "Parameters:jwt-signing-key" "..." --project Platform.AppHost ----
var jwtKey = builder.AddParameter("jwt-signing-key",
    () => "Hanger-Wearcast-LOCAL-DEV-ONLY-KEY-2026-11-17-Change-Before-Production", secret: true);
var aggregatorSecret = builder.AddParameter("aggregator-client-secret", () => "aggregator_secret", secret: true);
var pgPassword = builder.AddParameter("pg-password", () => "keycloak-pg-dev", secret: true);
var keycloakAdminPassword = builder.AddParameter("keycloak-admin-password", () => "admin123", secret: true);

const string identityServerAuthority = "http://localhost:5300";                          // issuer Duende IdentityServer
const string keycloakAuthority = "http://localhost:8080/realms/DevRealmDrivers";         // issuer Keycloak

// Спільні налаштування перевірки токенів (Platform.ServiceDefaults/Security): три Identity Provider-и, audience кожного сервісу своя
IResourceBuilder<ProjectResource> WithAuth(IResourceBuilder<ProjectResource> project, string identityServerAudience, string keycloakAudience) => project
    .WithEnvironment("Jwt__SigningKey", jwtKey)
    .WithEnvironment("IdentityServer__Authority", identityServerAuthority)
    .WithEnvironment("IdentityServer__Audience", identityServerAudience)
    .WithEnvironment("Keycloak__Authority", keycloakAuthority)
    .WithEnvironment("Keycloak__Audience", keycloakAudience);

// ---- Лаб. 09, Частина 1: Auth Service (ASP.NET Identity + JWT) ----
var auth = builder.AddProject<Projects.Auth_Api>("auth-api")
    .WithReference(identityDb).WaitFor(identityDb)
    .WithEnvironment("Jwt__SigningKey", jwtKey)
    .WithHttpHealthCheck("/health");

// ---- Лаб. 09, Частина 2: Duende IdentityServer (Authorization Code, Client Credentials) на фіксованому порту 5300 ----
var identityServer = builder.AddProject<Projects.Platform_IdentityServer>("identityserver")
    .WithReference(identityServerDb).WaitFor(identityServerDb)
    .WithEnvironment("IdentityServer__Authority", identityServerAuthority)
    .WithHttpHealthCheck("/health");

// ---- Лаб. 09, Частина 3 (траєкторія А): Keycloak + PostgreSQL. Realm і користувачів створює Pulumi: infra/keycloak ----
var keycloakPostgres = builder.AddPostgres("keycloak-postgres", password: pgPassword).WithDataVolume();
var keycloakDb = keycloakPostgres.AddDatabase("keycloakdb");
builder.AddContainer("keycloak", "quay.io/keycloak/keycloak", "26.0")
    .WithEnvironment("KC_BOOTSTRAP_ADMIN_USERNAME", "admin")
    .WithEnvironment("KC_BOOTSTRAP_ADMIN_PASSWORD", keycloakAdminPassword)   // лише для розробки
    .WithEnvironment("KC_DB", "postgres")
    .WithEnvironment("KC_DB_URL", "jdbc:postgresql://keycloak-postgres:5432/keycloakdb")
    .WithEnvironment("KC_DB_USERNAME", "postgres")
    .WithEnvironment("KC_DB_PASSWORD", pgPassword)
    .WithHttpEndpoint(port: 8080, targetPort: 8080, name: "http")
    .WithArgs("start-dev")
    .WaitFor(keycloakDb);

// ---- Сервіси. Порядок старту feedback, recommendations, wardrobe гарантує, що черги споживачів уже оголошені (Лаб. 08) ----
var feedback = WithAuth(builder.AddProject<Projects.Feedback_WebApi>("feedback-api")
    .WithReference(feedbackDb)
    .WaitFor(feedbackDb)
    .WithReference(redis).WaitFor(redis)
    .WithReference(rabbit).WaitFor(rabbit)
    .WithHttpHealthCheck("/health"), "feedback_api", "feedback-api");

var recommendations = WithAuth(builder.AddProject<Projects.Recommendations_Api>("recommendations-api")
    .WithReference(recommendationsDb)
    .WaitFor(recommendationsDb)
    .WithReference(rabbit).WaitFor(rabbit)
    .WaitFor(feedback)
    .WithHttpHealthCheck("/health"), "recommendations_api", "recommendations-api");

var wardrobe = WithAuth(builder.AddProject<Projects.Wardrobe_Api>("wardrobe-api")
    .WithReference(wardrobeDb)
    .WaitFor(wardrobeDb)
    .WithReference(redis).WaitFor(redis)
    .WithReference(rabbit).WaitFor(rabbit)
    .WaitFor(recommendations)
    .WithHttpHealthCheck("/health"), "wardrobe_api", "wardrobe-api");

// Лаб. 09: демо-сервіс платежів: доступ лише admin
var payments = WithAuth(builder.AddProject<Projects.Payments_Api>("payments-api")
    .WithHttpHealthCheck("/health"), "payments_api", "payments-api");

// ---- Лаб. 05: Aggregator опитує сервіси за логічними іменами; Лаб. 09: токен сервісу (Client Credentials) від IdentityServer ----
var aggregator = WithAuth(builder.AddProject<Projects.Platform_Aggregator>("aggregator")
    .WithReference(recommendations).WithReference(wardrobe).WithReference(feedback)
    .WithReference(redis).WaitFor(redis)
    .WaitFor(recommendations).WaitFor(wardrobe).WaitFor(feedback)
    .WaitFor(identityServer)
    .WithEnvironment("IdentityServer__ClientId", "aggregator_service")
    .WithEnvironment("IdentityServer__ClientSecret", aggregatorSecret)
    .WithHttpHealthCheck("/health"), "", "");

// ---- Лаб. 05: Gateway (YARP): єдина точка входу на порту 5000; Лаб. 09: валідує JWT ПЕРЕД проксіюванням, маршрути /auth і /users ----
WithAuth(builder.AddProject<Projects.Platform_ApiGateway>("gateway")
    .WithHttpEndpoint(port: 5000, name: "public")
    .WithExternalHttpEndpoints()
    .WithReference(recommendations).WithReference(wardrobe).WithReference(feedback)
    .WithReference(auth).WithReference(payments)
    .WithReference(aggregator)
    .WaitFor(aggregator).WaitFor(auth)
    .WithHttpHealthCheck("/health", endpointName: "public"), "", "");

builder.Build().Run();
