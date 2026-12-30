#!/usr/bin/env bash
# Stop the database for a minute. Does Kubernetes restart apps that were never broken?
source "$(dirname "$0")/../scripts/lib.sh"
title "4. Health checks: a database outage must not restart the app"

trap 'k scale statefulset/sqlserver --replicas=1 >/dev/null; k rollout status statefulset/sqlserver --timeout=5m >/dev/null; k rollout status deployment/orders-api --timeout=5m >/dev/null; k rollout status deployment/payments-api --timeout=5m >/dev/null; wait_for_working_orders; sleep 10' EXIT
before="$(restarts)"
say "Restarts so far: $before. Stopping SQL Server for 60 seconds."
k scale statefulset/sqlserver --replicas=0 >/dev/null
k wait --for=delete pod/sqlserver-0 --timeout=60s >/dev/null
sleep 60
after="$(restarts)"
say "Restarts now: $after"

# The deep check is on a private port. Steps before that change still have it on the public one.
kubectl --context "kind-$CLUSTER" port-forward deployment/orders-api 18081:8081 >/dev/null 2>&1 &
forward=$!
for _ in $(seq 1 10); do curl -s -m 15 -o /dev/null http://localhost:18081/health/deep && break; sleep 1; done
deep="$(curl -s -m 15 http://localhost:18081/health/deep || curl -s -m 15 "$URL/health/deep" || true)"
kill "$forward" 2>/dev/null || true
if [ -n "$deep" ]; then say "/health/deep says: $deep"; else say "/health/deep: not available"; fi

[ "$after" -gt "$before" ] && fail "Kubernetes restarted $((after - before)) healthy containers"
[ -z "$deep" ] && fail "no restarts, but nothing reports which dependency is down"
pass "no restarts, and the deep health check names the broken dependency"
