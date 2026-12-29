#!/usr/bin/env bash
# Create the Postgres and Sqlite migration for the current model changes.
#
# Usage: scripts/add-migration.sh <name>
#   <name>  creates Postgres<name> and Sqlite<name>
#
# Never connects to a database, start Mnema to apply them.
set -euo pipefail

cd "$(dirname "$0")/.."

name="${1:-}"
[[ "$name" =~ ^[A-Za-z][A-Za-z0-9_]*$ ]] || { echo "usage: $0 <name>" >&2; exit 1; }

export ASPNETCORE_ENVIRONMENT=Development
ef=(-p Mnema.Database -s Mnema.Server --no-build)

dotnet build Mnema.Server -v q -clp:ErrorsOnly

# The connection strings only pick the provider: Sqlite is used when there is none for Postgres
ConnectionStrings__Postgres="Host=localhost" \
  dotnet ef migrations add "Postgres$name" "${ef[@]}" -c MnemaDataContext -o Migrations
ConnectionStrings__Postgres="" ConnectionStrings__Sqlite="Data Source=:memory:" \
  dotnet ef migrations add "Sqlite$name" "${ef[@]}" -c SqliteMnemaDataContext -o SqliteMigrations

git status --short -- Mnema.Database
