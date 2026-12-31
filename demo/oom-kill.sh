#!/usr/bin/env bash
# Give orders-api less memory than it needs. Kubernetes kills the new pod, and the old pods keep serving.
# Not part of run-all.sh. Needs a version with a memory limit, so run it in AFTER.
source "$(dirname "$0")/../scripts/lib.sh"
title "8b. Resources: what an OOM kill looks like"

limit="$(k get deploy orders-api -o jsonpath='{.spec.template.spec.containers[0].resources.limits.memory}')"
request="$(k get deploy orders-api -o jsonpath='{.spec.template.spec.containers[0].resources.requests.memory}')"
if [ -z "$limit" ] || [ -z "$request" ]; then
  echo "orders-api has no memory limit in $CLUSTER. Run this against the fixed version." >&2
  exit 1
fi
too_low="${OOM_LIMIT:-20Mi}"

set_memory() { k set resources deployment/orders-api --limits="memory=$1" --requests="memory=$2" >/dev/null; }
trap 'say "Putting the $limit limit back."; set_memory "$limit" "$request"; k rollout status deployment/orders-api --timeout=3m >/dev/null; wait_for_working_orders' EXIT

say "The memory limit is $limit. Changing it to $too_low, less than .NET needs to start."
set_memory "$too_low" "$too_low"

killed=""
for _ in $(seq 1 60); do
  killed="$(k get pods -l app=orders-api -o jsonpath='{range .items[*]}{.metadata.name}{" "}{.status.containerStatuses[0].state.terminated.reason}{.status.containerStatuses[0].lastState.terminated.reason}{"\n"}{end}' |
    awk '$2 ~ /OOMKilled/ { print $1; exit }')"
  if [ -n "$killed" ]; then break; fi
  sleep 1
done
k get pods -l app=orders-api
if [ -z "$killed" ]; then fail "no pod was OOMKilled within 60 seconds"; fi

say "Why $killed was stopped:"
k describe pod "$killed" | grep -E '^ +(State|Last State|Reason|Exit Code|Restart Count):' | head -8
status="$(post /orders '{"product":"oom-demo","amount":10}' -o /dev/null -w '%{http_code}' || true)"
say "An order placed right now returns: $status"
[ "$status" = 200 ] && pass "the pod was OOMKilled, and the old pods still take orders"
fail "orders fail while the new pod is being killed"
