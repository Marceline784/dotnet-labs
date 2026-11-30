# Лаб. 09: аутентифікація та авторизація

Три підходи працюють одночасно, точка входу лишається та сама: Gateway (`http://localhost:5000`). Gateway валідує JWT ПЕРЕД проксіюванням (маршрути YARP з `AuthorizationPolicy`), кожен мікросервіс валідує токен ще раз ЛОКАЛЬНО, без звернення до Identity Provider під час запиту.

| Підхід | Код | Issuer | Адреса |
|---|---|---|---|
| ASP.NET Identity + JWT | `Services/Auth/Auth.Api` | `Hanger` (HS256) | `/auth/**`, `/users/**` через Gateway; база `IdentityDb` |
| Duende IdentityServer | `Platform.IdentityServer` | `http://localhost:5300` | `/.well-known/openid-configuration`; база `IdentityServerDb` |
| Keycloak + Pulumi | `infra/keycloak` | `http://localhost:8080/realms/DevRealmDrivers` | Admin Console `http://localhost:8080` (траєкторія А: контейнер + PostgreSQL в AppHost) |

Спільна перевірка токенів: `Platform.ServiceDefaults/Security` (`AddWearcastAuthentication`): policy scheme читає issuer токена й передає його в схему `Identity`, `IdentityServer` або `Keycloak`. Permissions витягує `PermissionResolver` (UMA `authorization`, Keycloak `resource_access` client roles, scopes IdentityServer, ролі Auth Service). Атрибут `[RequirePermission("ресурс:дія")]` стоїть на КОЖНОМУ endpoint контролерів Recommendations, Wardrobe, Feedback і Payments. gRPC-ендпоінти вимагають `ресурс:read`, Aggregator отримує токен через Client Credentials.

## Частина 1: Auth Service

Access token 15 хв (`userId`, `unique_name`, `email`, `role`), refresh token 7 днів у HttpOnly cookie `refreshToken` (path `/auth`), зберігається як SHA-256 хеш у `RefreshTokens`, ротація при кожному оновленні (повторне використання відкликаного токена відкликає всі токени користувача). Ролі `User` і `Admin` створюються при старті, адміністратор: `admin@wearcast.local` / `Admin123!`. Листи: mock, `GET /auth/dev/mailbox` (лише Development). Токени підтвердження email і скидання пароля одноразові, термін дії 2 год.

## Частина 2: IdentityServer

Clients: `postman` (Authorization Code, secret `secret`), `aggregator_service` (Client Credentials, secret `aggregator_secret`, scopes `*.read`), `swagger` (public, PKCE). ApiResources `recommendations_api`, `wardrobe_api`, `feedback_api`, `payments_api`; scopes `ресурс.read|write|delete` (payments: read|write). Користувачі: `alice` / `Alice123!`, `bob` / `Bob123!`.

## Частина 3: Keycloak

Resource servers (clients): `recommendations-api` (orders-api в методичці), `wardrobe-api` (products-api), `feedback-api`, `payments-api`. Scopes реалізовані як client roles `ресурс:дія`; realm-ролі `admin`, `manager`, `user`, `guest` це composite roles. Користувачі (пароль `Passw0rd!`): `alice.admin`, `john.manager`, `bob.user`, `eve.guest`.

| Роль | recommendations-api | wardrobe-api | feedback-api | payments-api |
|---|---|---|---|---|
| admin | усе | усе | усе | усе |
| manager | read, update, approve | read, update, publish | read, update, delete | немає |
| user | read, create | read | read, create, update | немає |
| guest | немає | read | read | немає |

## Endpoints і permissions

| Endpoint (через Gateway) | Permission |
|---|---|
| `GET /api/recommendations/{id}`, `GET /api/users/{id}/recommendations`, `GET /api/outfits/{id}` | `recommendations:read` |
| `POST /api/recommendations` | `recommendations:create` |
| `POST /api/outfits/{id}/status` | `recommendations:approve` |
| `DELETE /api/outfits/{id}` | `recommendations:delete` |
| `GET /api/wardrobe-items`, `GET /api/wardrobe-items/{id}`, `GET /api/categories` | `wardrobe:read` |
| `POST /api/wardrobe-items`, `POST /api/categories` | `wardrobe:create` |
| `PUT /api/wardrobe-items/{id}`, laundry, detail, images | `wardrobe:update` |
| `POST/DELETE /api/wardrobe-items/{id}/categories` | `wardrobe:publish` |
| `DELETE /api/wardrobe-items/{id}` | `wardrobe:delete` |
| `GET /api/feedback`, `GET /api/feedback/{id}` | `feedback:read` |
| `POST /api/feedback`, `POST /api/feedback/{id}/comments` | `feedback:create` |
| `PUT /api/feedback/{id}` | `feedback:update` |
| `DELETE /api/feedback/{id}` | `feedback:delete` |
| `GET /api/payments` / `POST /api/payments/process` / `POST /api/payments/refund` | `payments:read` / `payments:process` / `payments:refund` |

Повний перелік (включно з `api/users/**` Рекомендацій) видно в атрибутах `[RequirePermission]` контролерів.

## Міграції (виконуються одноразово, див. README)

```bash
dotnet ef migrations add InitialIdentity -p Services/Auth/Auth.Api -o Migrations
dotnet ef migrations add InitialPersistedGrant -c PersistedGrantDbContext -p Platform.IdentityServer -o Data/Migrations/PersistedGrantDb
dotnet ef migrations add InitialConfiguration -c ConfigurationDbContext -p Platform.IdentityServer -o Data/Migrations/ConfigurationDb
dotnet ef migrations add InitialApplication -c ApplicationDbContext -p Platform.IdentityServer -o Data/Migrations/ApplicationDb
```
Без міграцій сервіси при старті створюють таблиці напряму (fallback), але для здачі міграції мають бути в репозиторії.

## Перевірка

```bash
bash scripts/lab09-auth.sh      # Auth Service: login адміна, users, 401 без токена, IdentityServer Client Credentials
bash scripts/lab09-matrix.sh    # Keycloak: фактичні коди відповідей для admin, manager, user, guest
```
Postman: `docs/lab09-postman.json` (змінна `gateway` = `http://localhost:5000`).
