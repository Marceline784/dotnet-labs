#!/usr/bin/env bash
# Лаб. 08: події через Gateway (AppHost має працювати). Запуск: bash scripts/lab08-smoke.sh
BASE=http://localhost:5000
ITEM=${1:-1}

echo "=== Річ $ITEM у Гардеробі (власник і поточні slot/layer)"
JSON=$(curl -s "$BASE/api/wardrobe-items/$ITEM")
echo "$JSON"
SLOT=$(echo "$JSON" | sed -E 's/.*"slot":"([^"]+)".*/\1/')
LAYER=$(echo "$JSON" | sed -E 's/.*"layer":"([^"]+)".*/\1/')
OWNER=$(echo "$JSON" | sed -E 's/.*"ownerUserId":([0-9]+).*/\1/')
NAME="Річ Lab08 $(date +%H:%M:%S)"

echo; echo "=== PUT: нова назва '$NAME' -> подія WardrobeItemChangedEvent"
curl -s -X PUT "$BASE/api/wardrobe-items/$ITEM" -H "Content-Type: application/json" \
  -d "{\"name\":\"$NAME\",\"slot\":\"$SLOT\",\"layer\":\"$LAYER\"}" -o /dev/null -w "%{http_code}\n"
sleep 3
echo "=== Копія в Рекомендаціях (GET /api/users/$OWNER/wardrobe)"
curl -s "$BASE/api/users/$OWNER/wardrobe" | grep -o "\"name\":\"[^\"]*\"" | head -20

DN="Користувач $(date +%H:%M:%S)"
echo; echo "=== PUT: нове ім'я користувача $OWNER '$DN' -> подія UserDisplayNameChangedEvent"
curl -s -X PUT "$BASE/api/users/$OWNER/display-name" -H "Content-Type: application/json" \
  -d "{\"displayName\":\"$DN\"}" -w "\n%{http_code}\n"
sleep 3
echo "=== Відгуки (author.displayName)"
curl -s "$BASE/api/feedback?authorUserId=$OWNER&pageSize=5" | grep -o "\"authorName\":\"[^\"]*\"\|\"displayName\":\"[^\"]*\"" | head
