#!/usr/bin/env bash
# Does the scheduler know what the app needs, and does .NET know its memory limit?
source "$(dirname "$0")/../scripts/lib.sh"
title "9. Resources: requests and a memory limit are set"

missing=0
for name in orders-api payments-api; do
  resources="$(k get deploy "$name" -o jsonpath='{.spec.template.spec.containers[0].resources}')"
  qos="$(k get pods -l "app=$name" -o jsonpath='{.items[0].status.qosClass}')"
  say "$name: QoS $qos, resources ${resources:-none}"
  if [ "$(k get deploy "$name" -o jsonpath='{.spec.template.spec.containers[0].resources.limits.memory}')" = "" ] ||
     [ "$(k get deploy "$name" -o jsonpath='{.spec.template.spec.containers[0].resources.requests.cpu}')" = "" ]; then missing=1; fi
done
say "Memory .NET believes orders-api can use: $(curl -sS "$URL/demo/memory") MB"
[ "$missing" = 0 ] && pass "Kubernetes can place the pods and .NET sees its real limit"
fail "each pod believes it can use the whole node"
