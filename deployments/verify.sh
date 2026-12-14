#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
sh deployments/build.sh
dotnet tool restore
dotnet format FitnessClub.sln --no-restore --verify-no-changes --severity warn --exclude DataAccessLayer/Migrations
dotnet dotnet-ef migrations has-pending-model-changes --project DataAccessLayer --startup-project WebApi --configuration Release --no-build
results=$(mktemp -d)
trap 'rm -rf "$results"' EXIT
dotnet test FitnessClub.sln -c Release --no-build --results-directory "$results" --logger 'trx;LogFileName=club.trx'
grep -q '<UnitTestResult ' "$results/club.trx" || { echo "Test run returned no results" >&2; exit 1; }
if grep '<UnitTestResult ' "$results/club.trx" | grep -qv 'outcome="Passed"'; then
    echo "Test run includes skipped or failed tests" >&2
    exit 1
fi
mkdir -p artifacts/tests
cp "$results/club.trx" artifacts/tests/
