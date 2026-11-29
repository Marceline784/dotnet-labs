#!/usr/bin/env bash
# Лаб. 07: навантаження для метрик і resilience через Gateway (AppHost має працювати). Запуск: bash scripts/lab07-smoke.sh
BASE=http://localhost:5000
h() { echo; echo "=== $*"; }

h "Gateway: health"
curl -s -o /dev/null -w "live %{http_code}\n" "$BASE/health/live"
curl -s -w "\nready %{http_code}\n" "$BASE/health/ready"

h "Aggregator x20: метрики Polly/кеш (під час зупинки feedback-api видно OnRetry і OnCircuitOpened)"
for i in $(seq 1 20); do
  curl -s -o /dev/null -w "%{http_code} %{time_total}s\n" "$BASE/api/aggregator/recommendations/1/full"
  sleep 0.5
done

h "Рекомендації й речі: операції для метрик"
for i in 1 2 3; do curl -s -o /dev/null -w "%{http_code} %{time_total}s\n" "$BASE/api/wardrobe-items?page=1&pageSize=5"; done
curl -s -o /dev/null -w "%{http_code}\n" "$BASE/api/feedback?page=1"
echo
echo "Health сервісів: у Dashboard відкрийте URL сервісу + /health/ready (Resources -> endpoint)."
