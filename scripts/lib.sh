# Shared settings and helpers. Sourced by the other scripts.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
CLUSTER="${CLUSTER:-k8s-readiness}"
URL="${URL:-http://localhost:8080}"

# Git Bash would turn this path, which is inside the SQL Server container, into a Windows path.
export MSYS2_ARG_CONV_EXCL=/opt/mssql-tools18

# Always talk to the demo cluster, whatever kubectl context you have selected.
k() { kubectl --context "kind-$CLUSTER" "$@"; }

say() { printf '  %s\n' "$*"; }
title() { printf '\n== %s\n' "$*"; }
pass() { printf '  PASS  %s\n' "$*"; exit 0; }
fail() { printf '  FAIL  %s\n' "$*"; exit 1; }

post() { curl -sS -m 15 -H 'Content-Type: application/json' -d "$2" "${@:3}" "$URL$1"; }

wait_for_orders() {
  local i
  for i in $(seq 1 60); do
    if curl -sf -m 3 -o /dev/null "$URL/demo/currency"; then return 0; fi
    sleep 1
  done
  echo "orders-api did not answer on $URL" >&2
  return 1
}

# Waits until a real order goes through, so one check never affects the next.
wait_for_working_orders() {
  local i
  for i in $(seq 1 60); do
    if [ "$(post /orders '{"product":"warm-up","amount":1}' -o /dev/null -w '%{http_code}' 2>/dev/null)" = 200 ]; then return 0; fi
    sleep 1
  done
  echo "orders-api is not accepting orders" >&2
  return 1
}

# Image currently running, for example orders-api:3f2c1ab
running_image() { k get deploy "$1" -o jsonpath='{.spec.template.spec.containers[0].image}'; }

# Total container restarts across both services.
restarts() {
  k get pods -l 'app in (orders-api, payments-api)' \
    -o jsonpath='{range .items[*]}{.status.containerStatuses[0].restartCount}{"\n"}{end}' |
    awk '{ total += $1 } END { print total + 0 }'
}
