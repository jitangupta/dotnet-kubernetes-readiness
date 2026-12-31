#!/usr/bin/env bash
# Place one order, then find it in the logs of both services with a single ID.
source "$(dirname "$0")/../scripts/lib.sh"
title "6. Logging: follow one order across both services"

headers="$(mktemp)"
trap 'rm -f "$headers"' EXIT
body="$(post /orders '{"product":"log-demo","amount":10}' -D "$headers")"
say "Order response: $(head -1 "$headers" | tr -d '\r') $body"
trace="$(tr -d '\r' < "$headers" | awk 'tolower($1) == "x-trace-id:" { print $2 }')"
sleep 2
lines() { k logs -l "app=$1" --tail=-1 --since=60s; }

if [ -z "$trace" ]; then
  say "kubectl logs, last minute: orders-api $(lines orders-api | wc -l | tr -d ' ') lines, payments-api $(lines payments-api | wc -l | tr -d ' ') lines"
  fail "the response has no trace ID to search for"
fi
orders="$(lines orders-api | grep -c "$trace" || true)"
payments="$(lines payments-api | grep -c "$trace" || true)"
say "Trace $trace: $orders lines in orders-api, $payments lines in payments-api"
if [ "$orders" -gt 0 ] && [ "$payments" -gt 0 ]; then pass "one ID finds the order in both services"; fi
fail "the order cannot be followed across both services"
