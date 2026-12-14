#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
dotnet restore FitnessClub.sln --locked-mode
dotnet build FitnessClub.sln --no-restore -c Release
dotnet publish WebApi/WebApi.csproj --no-build -c Release -o artifacts/api
