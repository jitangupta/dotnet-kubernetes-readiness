#!/usr/bin/env bash
# Which user does the container run as, and does it ship the SDK?
source "$(dirname "$0")/../scripts/lib.sh"
title "3. Dockerfile: small image, no SDK, not root"

bad=0
for name in orders-api payments-api; do
  image="$(running_image "$name")"
  user="$(docker image inspect "$image" --format '{{.Config.User}}')"
  container="$(docker create "$image")"
  files="$(docker export "$container" | tar -t)"
  size="$(docker export "$container" | wc -c | awk '{ printf "%.0f MB", $1 / 1000000 }')"
  docker rm "$container" >/dev/null
  sdk=no
  if grep -q '^usr/share/dotnet/sdk/' <<<"$files"; then sdk=yes; fi
  say "$image: $size unpacked, user '${user:-root}', contains SDK: $sdk"
  if [ "$sdk" = yes ] || [ -z "$user" ] || [ "$user" = root ] || [ "$user" = 0 ]; then bad=1; fi
done
[ "$bad" = 0 ] && pass "runtime-only image running as a non-root user"
fail "the image runs as root or ships the .NET SDK"
