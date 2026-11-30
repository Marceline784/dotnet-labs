#!/usr/bin/env bash
# Лаб. 09, Частини 1 і 2: Auth Service і IdentityServer (AppHost має працювати). Запуск: bash scripts/lab09-auth.sh
GW=http://localhost:5000
IDS=http://localhost:5300
field() { sed -E "s/.*\"$1\":\"([^\"]+)\".*/\\1/"; }

echo "=== 1. Без токена через Gateway: очікуємо 401"
curl -s -o /dev/null -w "GET /api/feedback -> %{http_code}\n" "$GW/api/feedback"

echo; echo "=== 2. Auth Service: login адміна (admin / Admin123!)"
LOGIN=$(curl -s -X POST "$GW/auth/login" -H "Content-Type: application/json" \
  -d '{"usernameOrEmail":"admin","password":"Admin123!"}')
ADMIN=$(echo "$LOGIN" | field accessToken)
echo "access token: ${ADMIN:0:40}... (декодуйте на jwt.io: userId, unique_name, role)"

echo; echo "=== 3. З токеном Admin"
curl -s -o /dev/null -w "GET /users (Admin) -> %{http_code}\n" "$GW/users" -H "Authorization: Bearer $ADMIN"
curl -s -o /dev/null -w "GET /api/feedback -> %{http_code}\n" "$GW/api/feedback" -H "Authorization: Bearer $ADMIN"
curl -s -o /dev/null -w "GET /api/payments -> %{http_code}\n" "$GW/api/payments" -H "Authorization: Bearer $ADMIN"

echo; echo "=== 4. IdentityServer: Client Credentials (aggregator_service)"
CC=$(curl -s -X POST "$IDS/connect/token" -d grant_type=client_credentials \
  -d client_id=aggregator_service -d client_secret=aggregator_secret \
  -d "scope=recommendations.read wardrobe.read feedback.read")
echo "$CC"
TOKEN=$(echo "$CC" | field access_token)
echo "Токен без sub користувача (перевірте на jwt.io). Виклик API:"
curl -s -o /dev/null -w "GET /api/feedback (scope feedback.read) -> %{http_code}\n" "$GW/api/feedback" -H "Authorization: Bearer $TOKEN"
curl -s -o /dev/null -w "GET /api/payments (немає scope) -> %{http_code}\n" "$GW/api/payments" -H "Authorization: Bearer $TOKEN"
