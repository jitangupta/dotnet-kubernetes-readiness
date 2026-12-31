#!/usr/bin/env bash
# Three times, ten customers order at the same moment, with 3 pods running. How many confirmation emails go out?
source "$(dirname "$0")/../scripts/lib.sh"
title "9. Background jobs: each customer gets one email, not one per pod"

product="email-demo-$(date +%s)"
for _ in 1 2 3; do
  for _ in 1 2 3 4 5 6 7 8 9 10; do
    post /orders "{\"product\":\"$product\",\"amount\":10}" -o /dev/null &
  done
  wait
  sleep 4
done
say "30 orders placed. Waiting until each one has at least one email."
for _ in $(seq 1 90); do
  counts="$(curl -sS "$URL/demo/emails/$product")"
  if ! grep -q '"emails":0' <<<"$counts"; then break; fi
  sleep 2
done
sleep 6 # time for late duplicates to arrive
counts="$(curl -sS "$URL/demo/emails/$product")"
say "Emails sent per order: $(grep -oE '"emails":[0-9]+' <<<"$counts" | cut -d: -f2 | tr '\n' ' ')"
orders="$(grep -o '"emails":' <<<"$counts" | grep -c . || true)"
exact="$(grep -oE '"emails":1[},]' <<<"$counts" | grep -c . || true)"
[ "$orders" = 30 ] && [ "$exact" = 30 ] && pass "30 orders, 30 emails"
fail "$((orders - exact)) of $orders orders did not get exactly one email"
