namespace WearcastKeycloak;

/// <summary>
/// Матриця Лаб. 09 (таблиці 6 і 7), адаптована до доменів платформи: orders-api це recommendations-api, products-api це wardrobe-api,
/// додатково feedback-api. Permissions (scopes) кожного Resource Server реалізовані як client roles з назвами «ресурс:дія»;
/// realm-ролі це composite roles із наборів client roles за матрицею.
/// </summary>
public static class Permissions
{
    /// <summary>Resource server -> повний набір permissions.</summary>
    public static readonly Dictionary<string, string[]> ResourceServers = new()
    {
        ["recommendations-api"] = ["recommendations:read", "recommendations:create", "recommendations:update", "recommendations:delete", "recommendations:approve"],
        ["wardrobe-api"]        = ["wardrobe:read", "wardrobe:create", "wardrobe:update", "wardrobe:delete", "wardrobe:publish"],
        ["feedback-api"]        = ["feedback:read", "feedback:create", "feedback:update", "feedback:delete"],
        ["payments-api"]        = ["payments:read", "payments:process", "payments:refund"]
    };

    /// <summary>Realm-роль -> permissions (admin отримує все, payments лише admin).</summary>
    public static readonly Dictionary<string, string[]> RoleMatrix = new()
    {
        ["admin"] = ResourceServers.SelectMany(r => r.Value).ToArray(),
        ["manager"] =
        [
            "recommendations:read", "recommendations:update", "recommendations:approve",
            "wardrobe:read", "wardrobe:update", "wardrobe:publish",
            "feedback:read", "feedback:update", "feedback:delete"
        ],
        ["user"] =
        [
            "recommendations:read", "recommendations:create",
            "wardrobe:read",
            "feedback:read", "feedback:create", "feedback:update"
        ],
        ["guest"] = ["wardrobe:read", "feedback:read"]
    };

    public static string ResourceOf(string permission) => permission[..permission.IndexOf(':')];
}
