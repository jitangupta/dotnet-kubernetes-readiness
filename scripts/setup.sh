#!/usr/bin/env bash
# Creates the kind cluster with SQL Server, Redis and the database tables.
source "$(dirname "$0")/lib.sh"

for tool in docker kind kubectl curl git; do
  command -v "$tool" >/dev/null || { echo "Please install $tool first." >&2; exit 1; }
done

if ! kind get clusters 2>/dev/null | grep -qx "$CLUSTER"; then
  kind create cluster --name "$CLUSTER" --config "${KIND_CONFIG:-$ROOT/infra/kind-config.yaml}" --wait 120s
fi

k apply -f "$ROOT/infra/dependencies.yaml"
echo "Waiting for SQL Server and Redis. The first run downloads about 500 MB."
k rollout status statefulset/sqlserver --timeout=15m
k rollout status deployment/redis --timeout=5m

k exec -i sqlserver-0 -- bash -c \
  '/opt/mssql-tools18/bin/sqlcmd -C -b -S localhost -U sa -P "$MSSQL_SA_PASSWORD"' < "$ROOT/infra/schema.sql"
echo "Cluster ready. Next: ./scripts/deploy.sh step-00-before"
