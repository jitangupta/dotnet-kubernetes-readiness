#!/usr/bin/env bash
# Runs every check against whatever version is deployed and prints a score.
source "$(dirname "$0")/../scripts/lib.sh"

passed=0; summary=""
for check in "$ROOT"/demo/0*.sh; do
  if bash "$check"; then result=PASS; passed=$((passed + 1)); else result=FAIL; fi
  summary="$summary  $result  $(basename "$check" .sh)"$'\n'
done
title "Score for $(running_image orders-api): $passed of 9"
printf '%s' "$summary"
[ "$passed" = 9 ]
