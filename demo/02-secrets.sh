#!/usr/bin/env bash
# Can anyone who pulls the image read the database password?
source "$(dirname "$0")/../scripts/lib.sh"
title "2. Secrets: no passwords inside the image"

found=0
for name in orders-api payments-api; do
  image="$(running_image "$name")"
  container="$(docker create "$image")"
  settings="$(docker cp "$container:/app/appsettings.json" - | tar -xO)"
  docker rm "$container" >/dev/null
  if grep -qi 'password=' <<<"$settings"; then
    say "$image: appsettings.json contains a database password"
    found=1
  else
    say "$image: no password in appsettings.json"
  fi
done
[ "$found" = 0 ] && pass "the images carry no database password"
fail "anyone who can pull the image can read the database password"
