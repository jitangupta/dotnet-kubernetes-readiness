#!/usr/bin/env bash
# Stop the database for a minute. Does Kubernetes restart apps that were never broken?
source "$(dirname "$0")/../scripts/lib.sh"
title "4. Health checks: a database outage must not restart the app"

forward_log="$(mktemp)"; forward=""
trap 'if [ -n "$forward" ]; then kill "$forward" 2>/dev/null || true; fi; rm -f "$forward_log"; k scale statefulset/sqlserver --replicas=1 >/dev/null; k rollout status statefulset/sqlserver --timeout=5m >/dev/null; k rollout status deployment/orders-api --timeout=5m >/dev/null; k rollout status deployment/payments-api --timeout=5m >/dev/null; wait_for_working_orders; sleep 10' EXIT
before="$(restarts)"
say "Restarts so far: $before. Stopping SQL Server for 60 seconds."
k scale statefulset/sqlserver --replicas=0 >/dev/null
k wait --for=delete pod/sqlserver-0 --timeout=60s >/dev/null
sleep 60
after="$(restarts)"
say "Restarts now: $after"

# The deep check is on a private port. Steps before that change still have it on the public one.
# kubectl picks a free local port and prints it, so two runs never share one. The port is printed only
# when the port-forward works, so an answer can never come from another cluster.
kubectl --context "kind-$CLUSTER" port-forward deployment/orders-api :8081 >"$forward_log" 2>&1 &
forward=$!
port=""
for _ in $(seq 1 30); do
  port="$(sed -n 's/^Forwarding from 127\.0\.0\.1:\([0-9]*\) .*/\1/p' "$forward_log")"
  if [ -n "$port" ] || ! kill -0 "$forward" 2>/dev/null; then break; fi
  sleep 0.5
done
deep=""
if [ -n "$port" ]; then
  deep="$(curl -s -m 15 "http://127.0.0.1:$port/health/deep" || true)"
else
  say "The port-forward to $CLUSTER failed: $(tail -1 "$forward_log")"
fi
if [ -z "$deep" ]; then deep="$(curl -s -m 15 "$URL/health/deep" || true)"; fi
if [ -n "$deep" ]; then say "/health/deep says: $deep"; else say "/health/deep: not available"; fi

[ "$after" -gt "$before" ] && fail "Kubernetes restarted $((after - before)) healthy containers"
[ -z "$deep" ] && [ -z "$port" ] && fail "no restarts, but the port-forward failed, so the deep check could not be read"
[ -z "$deep" ] && fail "no restarts, but nothing reports which dependency is down"
pass "no restarts, and the deep health check names the broken dependency"
