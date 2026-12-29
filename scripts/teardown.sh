#!/usr/bin/env bash
# Deletes the demo cluster and everything in it.
source "$(dirname "$0")/lib.sh"
kind delete cluster --name "$CLUSTER"
