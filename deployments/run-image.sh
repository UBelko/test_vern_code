#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
postgres=$(sh deployments/compose.sh ps -q postgres)
network=$(docker inspect --format '{{range $name, $_ := .NetworkSettings.Networks}}{{$name}}{{end}}' "$postgres")
exec docker run --rm --stop-timeout 35 --network "$network" \
    -p "127.0.0.1:${PORT:-5080}:8080" \
    -e "ConnectionStrings__Postgres=Host=postgres;Database=club;Username=club;Password=club" \
    -e ConnectionStrings__Redis=redis:6379 \
    -e AutoMapper__LicenseKey \
    "${IMAGE:-fitnessclub:local}"
