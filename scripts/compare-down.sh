#!/usr/bin/env bash
# Deletes the two comparison clusters, and no other cluster.
source "$(dirname "$0")/lib.sh"
for cluster in shop-before shop-after; do
  kind delete cluster --name "$cluster"
done
