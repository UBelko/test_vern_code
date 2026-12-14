#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
curl -fsS "${API_URL:-http://localhost:5080}/swagger/v1/swagger.json" -o "$tmp/openapi.json"
grep -q '"title": "Fitness Club API"' "$tmp/openapi.json" || { echo "Unexpected API at this address" >&2; exit 1; }
printf '\n' >> "$tmp/openapi.json"
cp "$tmp/openapi.json" docs/openapi.json
