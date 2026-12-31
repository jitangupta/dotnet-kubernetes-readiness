#!/usr/bin/env bash
# Creates shop-before (step-00-before) and shop-after (HEAD) for a side-by-side comparison.
# Safe to run again: existing clusters are kept, and both versions are deployed again.
source "$(dirname "$0")/lib.sh"

MIN_MEMORY_MB="${COMPARE_MIN_MEMORY_MB:-5800}"

for tool in docker kind kubectl curl git; do
  command -v "$tool" >/dev/null || { echo "Please install $tool first." >&2; exit 1; }
done

check_memory() {
  local bytes mb
  bytes="$(docker info --format '{{.MemTotal}}')" || { echo "Docker is not running." >&2; return 1; }
  mb=$((bytes / 1024 / 1024))
  say "Docker memory: $mb MB. Needed: $MIN_MEMORY_MB MB."
  if [ "$mb" -lt "$MIN_MEMORY_MB" ]; then
    echo "Give Docker more memory, or record with one cluster at a time." >&2
    return 1
  fi
}

# Prints what is listening on a local port, or nothing if the port is free.
port_owner() {
  local port="$1" container status=0 pid
  container="$(docker ps --filter "publish=$port" --format '{{.Names}}')"
  if [ -n "$container" ]; then echo "$container"; return; fi
  # On Windows, a shell inside WSL cannot see programs that listen on the Windows side.
  if command -v netstat.exe >/dev/null; then
    pid="$(netstat.exe -ano -p tcp | tr -d '\r' | awk -v port=":$port" '
      $4 == "LISTENING" && substr($2, length($2) - length(port) + 1) == port { print $5; exit }')"
    if [ -n "$pid" ]; then echo "Windows process $pid"; return; fi
    # In Git Bash that list is complete. The check below would be wrong there, because Windows is slow to refuse.
    if [ -z "${WSL_DISTRO_NAME:-}" ]; then return; fi
  fi
  # 7 means the connection was refused, so nothing is listening.
  curl -s -m 2 -o /dev/null "http://127.0.0.1:$port" || status=$?
  if [ "$status" != 7 ]; then echo "another program"; fi
}

check_port() {
  local port="$1" cluster="$2" owner
  owner="$(port_owner "$port")"
  case "$owner" in
    "") say "Port $port is free." ;;
    "$cluster-control-plane") say "Port $port is already used by $cluster." ;;
    k8s-readiness-control-plane)
      echo "Port $port is used by the k8s-readiness cluster. To delete that cluster and its data, run:" >&2
      echo "  kind delete cluster --name k8s-readiness" >&2
      return 1
      ;;
    *) echo "Port $port is used by $owner. Stop it, then run this script again." >&2; return 1 ;;
  esac
}

# A cluster can be left stopped, for example after Docker restarts.
start_if_stopped() {
  local node="$CLUSTER-control-plane"
  if [ "$(docker container inspect -f '{{.State.Running}}' "$node" 2>/dev/null)" != false ]; then return 0; fi
  say "Starting the stopped cluster $CLUSTER."
  docker start "$node" >/dev/null
  for _ in $(seq 1 60); do
    # Right after a start, Kubernetes still shows the old "ready" status, so ask the database itself.
    # shellcheck disable=SC2016
    if k exec sqlserver-0 -- bash -c '/opt/mssql-tools18/bin/sqlcmd -C -b -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d Shop -Q "SELECT 1"' >/dev/null 2>&1; then return 0; fi
    sleep 2
  done
  echo "The database in $CLUSTER did not start. To begin again, run ./scripts/compare-down.sh first." >&2
  return 1
}

title "Checking memory and ports"
problems=0
check_memory || problems=1
check_port 8090 shop-before || problems=1
check_port 8080 shop-after || problems=1
if [ "$problems" != 0 ]; then echo "Nothing was created." >&2; exit 1; fi

for side in before after; do
  ref=HEAD
  if [ "$side" = before ]; then ref=step-00-before; fi
  source "$ROOT/scripts/use.sh" "$side"
  title "$CLUSTER on $URL"
  start_if_stopped
  "$ROOT/scripts/setup.sh"
  "$ROOT/scripts/deploy.sh" "$ref"
done

title "Both clusters are ready"
for side in before after; do
  source "$ROOT/scripts/use.sh" "$side"
  version
done
