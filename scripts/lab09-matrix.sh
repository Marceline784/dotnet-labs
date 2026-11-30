#!/usr/bin/env bash
# Лаб. 09, Частина 3: матриця доступу Keycloak (після pulumi up). Запуск: bash scripts/lab09-matrix.sh
# 403 = доступ заборонено; 401 = токен не прийнято; будь-який інший код (200, 400, 404, 500 через порожнє тіло) = permission є.
GW=http://localhost:5000
KC=http://localhost:8080/realms/DevRealmDrivers/protocol/openid-connect/token

token() {
  curl -s -X POST "$KC" -d grant_type=password -d client_id=wearcast.cli \
    -d username="$1" -d password='Passw0rd!' | sed -E 's/.*"access_token":"([^"]+)".*/\1/'
}
ADMIN=$(token alice.admin); MANAGER=$(token john.manager); USER=$(token bob.user); GUEST=$(token eve.guest)
[ ${#ADMIN} -gt 100 ] || { echo "Не вдалося отримати токени: виконайте pulumi up в infra/keycloak"; exit 1; }

call() { # метод шлях [тіло]
  local m=$1 p=$2 b=${3:-}
  printf "%-8s %-36s" "$m" "$p"
  for t in "$ADMIN" "$MANAGER" "$USER" "$GUEST"; do
    code=$(curl -s -o /dev/null -w "%{http_code}" -X "$m" "$GW$p" -H "Authorization: Bearer $t" \
      -H "Content-Type: application/json" ${b:+-d "$b"})
    printf " %-6s" "$code"
  done
  echo
}

printf "%-8s %-36s %-7s%-7s%-7s%-7s\n" METHOD ENDPOINT admin manager user guest
call GET    /api/recommendations/1
call POST   /api/recommendations '{}'
call POST   /api/outfits/1/status '{}'
call DELETE /api/outfits/999999
call GET    /api/wardrobe-items
call POST   /api/wardrobe-items '{}'
call PUT    /api/wardrobe-items/1 '{}'
call DELETE /api/wardrobe-items/999999
call GET    /api/feedback
call POST   /api/feedback '{}'
call PUT    /api/feedback/000000000000000000000000 '{}'
call DELETE /api/feedback/000000000000000000000000
call GET    /api/payments
call POST   /api/payments/process '{}'
call POST   /api/payments/refund '{}'
