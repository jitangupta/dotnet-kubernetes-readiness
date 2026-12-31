#!/usr/bin/env bash
# Log in once, then make 30 requests that land on different pods.
source "$(dirname "$0")/../scripts/lib.sh"
title "7. State: users stay logged in when there are 3 pods"

cookies="$(mktemp)"
trap 'rm -f "$cookies"' EXIT
post /login '{"userName":"asha"}' -c "$cookies" -o /dev/null
post /cart '{"product":"keyboard"}' -b "$cookies" -c "$cookies" -o /dev/null

logged_out=0; cart_lost=0
for _ in $(seq 1 30); do
  [ "$(curl -s -m 10 -o /dev/null -w '%{http_code}' -b "$cookies" "$URL/me")" = 200 ] || logged_out=$((logged_out + 1))
  [ "$(curl -s -m 10 -o /dev/null -w '%{http_code}' -b "$cookies" "$URL/cart")" = 200 ] || cart_lost=$((cart_lost + 1))
done
say "30 requests after login: logged out $logged_out times, cart missing $cart_lost times"
[ "$logged_out" = 0 ] && [ "$cart_lost" = 0 ] && pass "login and cart work on every pod"
fail "login or cart only works on the pod that created it"
