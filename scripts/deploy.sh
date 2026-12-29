#!/usr/bin/env bash
# Builds and deploys any step from steps.txt, or any commit, without changing your working tree.
#   ./scripts/deploy.sh step-00-before
#   ./scripts/deploy.sh                 (the current commit)
source "$(dirname "$0")/lib.sh"

name="${1:-HEAD}"
ref="$(awk -v step="$name" '$1 == step { print $2 }' "$ROOT/scripts/steps.txt")"
ref="${ref:-$name}"
tag="$(git -C "$ROOT" rev-parse --short "$ref^{commit}")"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
git -C "$ROOT" archive "$ref" src k8s | tar -x -C "$work"

title "Deploying $name ($tag)"
for service in orders:Orders payments:Payments; do
  name="${service%%:*}-api"
  project="${service##*:}.Api"
  # DOCKER_BUILD_FLAGS is empty unless you need extra flags, for example behind a company proxy.
  # shellcheck disable=SC2086
  docker build --quiet --provenance=false ${DOCKER_BUILD_FLAGS:-} \
    -t "$name:$tag" -f "$work/src/$project/Dockerfile" "$work/src"
  kind load docker-image "$name:$tag" --name "$CLUSTER"
done

# Start clean, so settings from the previously deployed version never leak into this one.
k delete deployment orders-api payments-api --ignore-not-found --wait
k wait --for=delete pod -l 'app in (orders-api, payments-api)' --timeout=90s 2>/dev/null || true

# The app reads its connection string from this Secret (from step 2 on). It is created here so that
# no manifest in git contains a password.
password="$(k get statefulset sqlserver -o jsonpath='{.spec.template.spec.containers[0].env[?(@.name=="MSSQL_SA_PASSWORD")].value}')"
k create secret generic shared-secrets --dry-run=client -o yaml \
  --from-literal="ConnectionStrings__Shop=Server=sqlserver,1433;Database=Shop;User Id=sa;Password=$password;TrustServerCertificate=true;Connect Timeout=3" |
  k apply -f - >/dev/null

for manifest in "$work"/k8s/*.yaml; do
  sed "s/IMAGE_TAG/$tag/" "$manifest" | k apply -f -
done
k rollout status deployment/payments-api --timeout=3m
k rollout status deployment/orders-api --timeout=3m
wait_for_working_orders
