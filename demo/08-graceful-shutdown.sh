#!/usr/bin/env bash
# Restart both services while 8 customers keep placing orders.
source "$(dirname "$0")/../scripts/lib.sh"
title "8. Shutdown: deploying must not fail customer requests"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
touch "$work/running"
for worker in 1 2 3 4 5 6 7 8; do
  while [ -e "$work/running" ]; do
    curl -s -m 15 -o /dev/null -w '%{http_code}\n' -H 'Content-Type: application/json' \
      -d '{"product":"deploy-demo","amount":10}' "$URL/orders" >> "$work/$worker.txt" || true
  done &
done

sleep 3
say "Orders are flowing. Restarting orders-api and payments-api."
k rollout restart deployment/orders-api deployment/payments-api >/dev/null
k rollout status deployment/orders-api --timeout=3m >/dev/null
k rollout status deployment/payments-api --timeout=3m >/dev/null
sleep 8
rm "$work/running"
wait

total="$(cat "$work"/*.txt | wc -l | tr -d ' ')"
failed="$(cat "$work"/*.txt | grep -vc '^200$' || true)"
say "Orders sent during the deployment: $total. Failed: $failed"
[ "$failed" = 0 ] && pass "no failed orders"
say "Status codes (000 means the connection failed): $(cat "$work"/*.txt | sort | uniq -c | awk '{ printf "%s x%s  ", $2, $1 }')"
fail "$failed customers saw an error"
