using Pulumi;
using Pulumi.Keycloak.Inputs;
using WearcastKeycloak;
using KC = Pulumi.Keycloak;
using KCO = Pulumi.Keycloak.OpenId;

// pulumi up створює в Keycloak (траєкторія А: контейнер з AppHost, http://localhost:8080): realm, resource servers із permissions,
// ролі за матрицею, clients (Authorization Code, Client Credentials, public + PKCE) і тестових користувачів.
return await Deployment.RunAsync(() =>
{
    const string realmName = "DevRealmDrivers";
    const string keycloakUrl = "http://localhost:8080";

    // ---------- Realm ----------
    var realm = new KC.Realm("realm", new KC.RealmArgs
    {
        RealmName = realmName,
        Enabled = true,
        DisplayName = "Wearcast (dev)",
        RegistrationAllowed = true,
        ResetPasswordAllowed = true,
        RememberMe = true,
        LoginTheme = "keycloak"
    });

    // ---------- Resource servers + client roles (permissions) ----------
    var resourceClients = new Dictionary<string, KCO.Client>();
    var permissionRoles = new Dictionary<string, KC.Role>();
    foreach (var (resourceServer, permissions) in Permissions.ResourceServers)
    {
        var client = new KCO.Client(resourceServer, new KCO.ClientArgs
        {
            RealmId = realm.Id,
            ClientId = resourceServer,
            Name = resourceServer,
            Enabled = true,
            AccessType = "CONFIDENTIAL",
            StandardFlowEnabled = false,
            DirectAccessGrantsEnabled = false,
            ServiceAccountsEnabled = false,
            ClientSecret = $"{resourceServer}-dev-secret"
        });
        resourceClients[resourceServer] = client;

        foreach (var permission in permissions)
        {
            permissionRoles[permission] = new KC.Role($"perm-{permission.Replace(':', '-')}", new KC.RoleArgs
            {
                RealmId = realm.Id,
                ClientId = client.Id,
                Name = permission,
                Description = $"Permission {permission} on {resourceServer}"
            });
        }
    }

    // ---------- Realm-ролі як composite roles за матрицею ----------
    var realmRoles = new Dictionary<string, KC.Role>();
    foreach (var (roleName, permissions) in Permissions.RoleMatrix)
    {
        var composite = new InputList<string>();
        foreach (var permission in permissions) composite.Add(permissionRoles[permission].Id);

        realmRoles[roleName] = new KC.Role($"role-{roleName}", new KC.RoleArgs
        {
            RealmId = realm.Id,
            Name = roleName,
            Description = $"Realm role {roleName}",
            CompositeRoles = composite
        });
    }

    // ---------- Clients ----------
    // Postman: Authorization Code Flow
    var postman = new KCO.Client("client-postman", new KCO.ClientArgs
    {
        RealmId = realm.Id,
        ClientId = "wearcast.postman",
        Name = "Postman",
        Enabled = true,
        AccessType = "CONFIDENTIAL",
        ClientSecret = "postman-dev-secret",
        StandardFlowEnabled = true,
        DirectAccessGrantsEnabled = true,
        ValidRedirectUris = { "https://oauth.pstmn.io/v1/callback" },
        WebOrigins = { "+" }
    });

    // Swagger: public client з PKCE
    var swagger = new KCO.Client("client-swagger", new KCO.ClientArgs
    {
        RealmId = realm.Id,
        ClientId = "wearcast.swagger",
        Name = "Swagger UI",
        Enabled = true,
        AccessType = "PUBLIC",
        StandardFlowEnabled = true,
        PkceCodeChallengeMethod = "S256",
        ValidRedirectUris = { "https://localhost:5001/swagger/oauth2-redirect.html", "http://localhost:5000/swagger/oauth2-redirect.html" },
        WebOrigins = { "+" }
    });

    // CLI: public client із Direct Access Grants (grant_type=password) для скриптів перевірки матриці
    var cli = new KCO.Client("client-cli", new KCO.ClientArgs
    {
        RealmId = realm.Id,
        ClientId = "wearcast.cli",
        Name = "Wearcast CLI",
        Enabled = true,
        AccessType = "PUBLIC",
        StandardFlowEnabled = false,
        DirectAccessGrantsEnabled = true
    });

    // Aggregator: Client Credentials Flow (service account)
    var aggregator = new KCO.Client("client-aggregator", new KCO.ClientArgs
    {
        RealmId = realm.Id,
        ClientId = "wearcast.aggregator",
        Name = "Aggregator service",
        Enabled = true,
        AccessType = "CONFIDENTIAL",
        ClientSecret = "aggregator-dev-secret",
        StandardFlowEnabled = false,
        ServiceAccountsEnabled = true
    });

    // Audience mappers: у токені кожного користувацького client є audience усіх resource servers,
    // тому відсутність permission дає 403 (а не 401 через невірний audience).
    foreach (var (clientKey, client) in new Dictionary<string, KCO.Client> { ["postman"] = postman, ["swagger"] = swagger, ["cli"] = cli })
    {
        foreach (var resourceServer in Permissions.ResourceServers.Keys)
        {
            new KCO.AudienceProtocolMapper($"aud-{clientKey}-{resourceServer}", new KCO.AudienceProtocolMapperArgs
            {
                RealmId = realm.Id,
                ClientId = client.Id,
                Name = $"aud-{resourceServer}",
                IncludedClientAudience = resourceServer,
                AddToAccessToken = true,
                AddToIdToken = false
            });
        }
    }

    // Client roles для service account Aggregator: лише читання (gRPC-виклики Aggregator)
    foreach (var permission in new[] { "recommendations:read", "wardrobe:read", "feedback:read" })
    {
        var resourceServer = Permissions.ResourceOf(permission) + "-api";
        new KCO.ClientServiceAccountRole($"aggregator-{permission.Replace(':', '-')}", new KCO.ClientServiceAccountRoleArgs
        {
            RealmId = realm.Id,
            ServiceAccountUserId = aggregator.ServiceAccountUserId,
            ClientId = resourceClients[resourceServer].Id,
            Role = permission
        });
    }
    foreach (var resourceServer in new[] { "recommendations-api", "wardrobe-api", "feedback-api" })
    {
        new KCO.AudienceProtocolMapper($"aud-aggregator-{resourceServer}", new KCO.AudienceProtocolMapperArgs
        {
            RealmId = realm.Id,
            ClientId = aggregator.Id,
            Name = $"aud-{resourceServer}",
            IncludedClientAudience = resourceServer,
            AddToAccessToken = true,
            AddToIdToken = false
        });
    }

    // ---------- Користувачі: по одному на роль ----------
    var users = new (string Username, string Role, string First, string Last)[]
    {
        ("alice.admin", "admin", "Alice", "Admin"),
        ("john.manager", "manager", "John", "Manager"),
        ("bob.user", "user", "Bob", "User"),
        ("eve.guest", "guest", "Eve", "Guest")
    };
    foreach (var (username, role, first, last) in users)
    {
        var user = new KC.User($"user-{username}", new KC.UserArgs
        {
            RealmId = realm.Id,
            Username = username,
            Enabled = true,
            Email = $"{username}@wearcast.local",
            EmailVerified = true,
            FirstName = first,
            LastName = last,
            // Temporary = false лише для навчального стенда: інакше Direct Access Grant вимагатиме зміни пароля
            InitialPassword = new UserInitialPasswordArgs { Value = "Passw0rd!", Temporary = false }
        });
        new KC.UserRoles($"userroles-{username}", new KC.UserRolesArgs
        {
            RealmId = realm.Id,
            UserId = user.Id,
            RoleIds = { realmRoles[role].Id }
        });
    }

    return new Dictionary<string, object?>
    {
        ["RealmUrl"] = $"{keycloakUrl}/realms/{realmName}",
        ["AdminConsoleUrl"] = $"{keycloakUrl}/admin/master/console/#/{realmName}",
        ["ClientIds"] = new[] { "wearcast.postman", "wearcast.swagger", "wearcast.cli", "wearcast.aggregator" },
        ["ClientSecrets"] = Output.CreateSecret(
            "wearcast.postman=postman-dev-secret; wearcast.aggregator=aggregator-dev-secret")
    };
});
