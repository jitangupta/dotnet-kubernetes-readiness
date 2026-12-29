#!/usr/bin/env bash
# Set an environment variable on the Deployment. Does the app use it?
source "$(dirname "$0")/../scripts/lib.sh"
title "1. Config order: environment variables must win over appsettings.json"

trap 'k set env deployment/orders-api Store__Currency- >/dev/null; k rollout status deployment/orders-api --timeout=3m >/dev/null' EXIT
say "appsettings.json says USD. Setting Store__Currency=EUR on the Deployment."
k set env deployment/orders-api Store__Currency=EUR >/dev/null
k rollout status deployment/orders-api --timeout=3m >/dev/null
sleep 3
wait_for_orders
currency="$(curl -sS "$URL/demo/currency")"
say "The app is using: $currency"
[ "$currency" = "EUR" ] && pass "the environment variable was used"
fail "the environment variable was ignored"
