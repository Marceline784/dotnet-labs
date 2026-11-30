using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Platform.ServiceDefaults.Security;

/// <summary>Вимога конкретного permission, наприклад «recommendations:update» (формат «ресурс:дія»).</summary>
public sealed class PermissionRequirement(string permission) : IAuthorizationRequirement
{
    public string Permission { get; } = permission;
}

/// <summary>
/// Позначає endpoint потрібним permission (Лаб. 09). Рішення «пропустити чи відхилити» приймає кожен мікросервіс ЛОКАЛЬНО,
/// без звернення до Identity Provider: permissions уже лежать у JWT.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirePermissionAttribute(string permission)
    : AuthorizeAttribute(PermissionPolicyProvider.Prefix + permission);

/// <summary>Створює політику «perm:ресурс:дія» на льоту, тому політики не потрібно реєструвати по одній.</summary>
public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
{
    public const string Prefix = "perm:";

    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (policyName.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new PermissionRequirement(policyName[Prefix.Length..]))
                .Build();
        }
        return await base.GetPolicyAsync(policyName);
    }
}

public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (PermissionResolver.Has(context.User, requirement.Permission))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Витягує permissions із токена будь-якого з трьох Identity Provider-ів платформи:
///  1) Keycloak (UMA/RPT): claim «authorization» = { permissions: [ { rsname, scopes: [...] } ] };
///  2) Keycloak (access token): claim «resource_access» = { "&lt;resource-server&gt;": { roles: ["recommendations:read", ...] } };
///  3) Duende IdentityServer: scopes «ресурс.read | ресурс.write | ресурс.delete» (user tokens і Client Credentials);
///  4) власний Auth Service (ASP.NET Identity): ролі Admin (усе) і User (базовий набір).
/// </summary>
public static class PermissionResolver
{
    private static readonly HashSet<string> WriteActions = ["create", "update", "approve", "publish", "process", "refund"];

    private static readonly HashSet<string> UserRolePermissions =
    [
        "recommendations:read", "recommendations:create",
        "wardrobe:read", "wardrobe:create", "wardrobe:update",
        "feedback:read", "feedback:create", "feedback:update"
    ];

    public static bool Has(ClaimsPrincipal user, string permission)
    {
        var separator = permission.IndexOf(':');
        if (separator <= 0) return false;
        var resource = permission[..separator];
        var action = permission[(separator + 1)..];

        foreach (var claim in user.FindAll("authorization"))
            if (RptContains(claim.Value, permission)) return true;

        foreach (var claim in user.FindAll("resource_access"))
            if (ResourceAccessContains(claim.Value, permission)) return true;

        foreach (var claim in user.FindAll("scope"))
            foreach (var scope in claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (ScopeGrants(scope, resource, action)) return true;

        foreach (var claim in user.FindAll("role"))
        {
            if (claim.Value == "Admin") return true;
            if (claim.Value == "User" && UserRolePermissions.Contains(permission)) return true;
        }
        return false;
    }

    private static bool ScopeGrants(string scope, string resource, string action)
    {
        var dot = scope.LastIndexOf('.');
        if (dot <= 0 || scope[..dot] != resource) return false;
        return scope[(dot + 1)..] switch
        {
            "read" => action == "read",
            "write" => WriteActions.Contains(action),
            "delete" => action == "delete",
            _ => false
        };
    }

    private static bool RptContains(string json, string permission)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("permissions", out var permissions)) return false;
            foreach (var item in permissions.EnumerateArray())
                if (item.TryGetProperty("scopes", out var scopes))
                    foreach (var s in scopes.EnumerateArray())
                        if (s.GetString() == permission) return true;
        }
        catch (JsonException) { }
        return false;
    }

    private static bool ResourceAccessContains(string json, string permission)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var resource in doc.RootElement.EnumerateObject())
                if (resource.Value.TryGetProperty("roles", out var roles))
                    foreach (var r in roles.EnumerateArray())
                        if (r.GetString() == permission) return true;
        }
        catch (JsonException) { }
        return false;
    }
}
