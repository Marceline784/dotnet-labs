using Duende.IdentityServer;
using Duende.IdentityServer.Models;

namespace Platform.IdentityServer;

/// <summary>
/// ApiResources (по одному на мікросервіс), ApiScopes (гранульовані дозволи: read / write / delete) і три clients.
/// Scopes мапляться на permissions мікросервісів: «ресурс.read» дає «ресурс:read», «ресурс.write» дає create/update/approve/publish,
/// «ресурс.delete» дає delete (PermissionResolver у Platform.ServiceDefaults).
/// </summary>
public static class Config
{
    public static IEnumerable<IdentityResource> IdentityResources =>
    [
        new IdentityResources.OpenId(),
        new IdentityResources.Profile()
    ];

    private static readonly string[] Services = ["recommendations", "wardrobe", "feedback", "payments"];

    public static IEnumerable<ApiScope> ApiScopes => Services
        .SelectMany(s => s == "payments"
            ? new[] { s + ".read", s + ".write" }
            : new[] { s + ".read", s + ".write", s + ".delete" })
        .Select(name => new ApiScope(name, $"{name} access"));

    public static IEnumerable<ApiResource> ApiResources => Services.Select(s => new ApiResource($"{s}_api", $"{s} API")
    {
        Scopes = ApiScopes.Where(x => x.Name.StartsWith(s + ".")).Select(x => x.Name).ToList()
    });

    private static readonly string[] AllScopes = Services
        .SelectMany(s => s == "payments" ? new[] { s + ".read", s + ".write" } : new[] { s + ".read", s + ".write", s + ".delete" })
        .ToArray();

    public static IEnumerable<Client> Clients =>
    [
        // Postman: Authorization Code (confidential client, PKCE за замовчуванням обов'язковий)
        new Client
        {
            ClientId = "postman",
            ClientName = "Postman",
            AllowedGrantTypes = GrantTypes.Code,
            ClientSecrets = { new Secret("secret".Sha256()) },
            RedirectUris = { "https://oauth.pstmn.io/v1/callback" },
            PostLogoutRedirectUris = { "https://oauth.pstmn.io/v1/callback" },
            AllowedScopes = [IdentityServerConstants.StandardScopes.OpenId, IdentityServerConstants.StandardScopes.Profile, .. AllScopes],
            AllowOfflineAccess = true,
            RequireConsent = false
        },
        // Aggregator: Client Credentials (service-to-service, без user context: у токені немає sub користувача)
        new Client
        {
            ClientId = "aggregator_service",
            ClientName = "Aggregator service",
            AllowedGrantTypes = GrantTypes.ClientCredentials,
            ClientSecrets = { new Secret("aggregator_secret".Sha256()) },
            AllowedScopes = ["recommendations.read", "wardrobe.read", "feedback.read"]
        },
        // Swagger UI: public client із PKCE (без client secret)
        new Client
        {
            ClientId = "swagger",
            ClientName = "Swagger UI",
            AllowedGrantTypes = GrantTypes.Code,
            RequirePkce = true,
            RequireClientSecret = false,
            RequireConsent = false,
            RedirectUris =
            {
                "https://localhost:5001/swagger/oauth2-redirect.html",
                "http://localhost:5000/swagger/oauth2-redirect.html"
            },
            AllowedCorsOrigins = { "https://localhost:5001", "http://localhost:5000" },
            AllowedScopes = [IdentityServerConstants.StandardScopes.OpenId, IdentityServerConstants.StandardScopes.Profile,
                "recommendations.read", "wardrobe.read", "feedback.read"]
        }
    ];
}
