using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

using Platform.ServiceDefaults.Security;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// Лаб. 09: єдина автентифікація платформи для всіх мікросервісів, Gateway і Aggregator. Policy scheme читає issuer токена
/// (без перевірки підпису) і передає токен у відповідну JwtBearer-схему, а та перевіряє його ЛОКАЛЬНО:
///   issuer = Jwt:Issuer (Hanger)             -> «Identity»        (Auth Service, ASP.NET Identity, HS256)
///   issuer = IdentityServer:Authority        -> «IdentityServer»  (Duende, ключі з discovery document)
///   issuer = Keycloak:Authority              -> «Keycloak»        (realm DevRealmDrivers, ключі з discovery document)
/// Мікросервіси не звертаються до Identity Provider під час запиту, а лише раз завантажують ключі.
/// </summary>
public static class WearcastAuthenticationExtensions
{
    public const string PolicyScheme = "Wearcast";
    public const string IdentityScheme = "Identity";
    public const string IdentityServerScheme = "IdentityServer";
    public const string KeycloakScheme = "Keycloak";

    public static TBuilder AddWearcastAuthentication<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        var config = builder.Configuration;
        var isDevelopment = builder.Environment.IsDevelopment();

        var jwtIssuer = config["Jwt:Issuer"] ?? "Hanger";
        var jwtAudience = config["Jwt:Audience"] ?? "Wearcast";
        var signingKey = config["Jwt:SigningKey"];
        var identityServerAuthority = config["IdentityServer:Authority"]?.TrimEnd('/');
        var keycloakAuthority = config["Keycloak:Authority"]?.TrimEnd('/');

        var issuers = new Dictionary<string, string>(StringComparer.Ordinal) { [jwtIssuer] = IdentityScheme };
        if (!string.IsNullOrWhiteSpace(identityServerAuthority)) issuers[identityServerAuthority] = IdentityServerScheme;
        if (!string.IsNullOrWhiteSpace(keycloakAuthority)) issuers[keycloakAuthority] = KeycloakScheme;

        var authentication = builder.Services.AddAuthentication(options =>
        {
            options.DefaultScheme = PolicyScheme;
            options.DefaultChallengeScheme = PolicyScheme;
        });

        authentication.AddPolicyScheme(PolicyScheme, "Wearcast multi-issuer", options =>
            options.ForwardDefaultSelector = context => SelectScheme(context, issuers));

        authentication.AddJwtBearer(IdentityScheme, options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtIssuer,
                ValidateAudience = true,
                ValidAudience = jwtAudience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = string.IsNullOrWhiteSpace(signingKey)
                    ? null
                    : new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = "unique_name",
                RoleClaimType = "role"
            };
        });

        if (!string.IsNullOrWhiteSpace(identityServerAuthority))
        {
            authentication.AddJwtBearer(IdentityServerScheme, options =>
            {
                options.Authority = identityServerAuthority;
                options.RequireHttpsMetadata = !isDevelopment;
                options.MapInboundClaims = false;
                options.TokenValidationParameters.NameClaimType = "name";
                ApplyAudience(options, config["IdentityServer:Audience"]);
            });
        }

        if (!string.IsNullOrWhiteSpace(keycloakAuthority))
        {
            authentication.AddJwtBearer(KeycloakScheme, options =>
            {
                options.Authority = keycloakAuthority;
                options.RequireHttpsMetadata = !isDevelopment;
                options.MapInboundClaims = false;
                options.TokenValidationParameters.NameClaimType = "preferred_username";
                ApplyAudience(options, config["Keycloak:Audience"]);
            });
        }

        builder.Services.AddAuthorization(options =>
            options.AddPolicy("authenticated", policy => policy.RequireAuthenticatedUser()));   // використовують маршрути YARP
        builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        builder.Services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        return builder;
    }

    /// <summary>Audience = ім'я ресурсу конкретного сервісу; без налаштування (Gateway, Aggregator) audience не перевіряється.</summary>
    private static void ApplyAudience(JwtBearerOptions options, string? audience)
    {
        if (string.IsNullOrWhiteSpace(audience))
            options.TokenValidationParameters.ValidateAudience = false;
        else
            options.Audience = audience;
    }

    private static string SelectScheme(HttpContext context, Dictionary<string, string> issuers)
    {
        var header = context.Request.Headers.Authorization.ToString();
        if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var token = header["Bearer ".Length..].Trim();
            var handler = new JwtSecurityTokenHandler();
            if (handler.CanReadToken(token))
            {
                var issuer = handler.ReadJwtToken(token).Issuer?.TrimEnd('/');
                if (issuer is not null && issuers.TryGetValue(issuer, out var scheme)) return scheme;
            }
        }
        return IdentityScheme;
    }
}
