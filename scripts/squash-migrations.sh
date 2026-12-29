#!/usr/bin/env bash
# Squash every migration this branch adds on top of main into one, for Postgres and then Sqlite.
#
# Usage: scripts/squash-migrations.sh <name>
#   <name>  creates Postgres<name> and Sqlite<name>
#
# Rolls the databases in appsettings.Development.json back to main, so data in columns and tables added on this branch
# is lost. Stop Mnema first. The new migrations are generated from the model: custom SQL and hand edits aren't kept.
#
# Compares with origin/main, set BASE to use something else.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"

base="${BASE:-origin/main}"
settings="Mnema.Server/config/appsettings.Development.json"
export ASPNETCORE_ENVIRONMENT=Development

die() { echo "$*" >&2; exit 1; }

# Names of the migrations in directory $2 at commit $1, oldest first
migrations() {
  git ls-tree --name-only "$1" "Mnema.Database/$2/" | sed -nE 's#.*/([0-9]{14}_[^./]+)\.cs$#\1#p' | LC_ALL=C sort
}

# The migrations in directory $1 that aren't on main
added() {
  LC_ALL=C comm -13 <(migrations "$base" "$1") <(migrations HEAD "$1")
}

# Everything that can be refused is checked here, before a database or file is touched
check() {
  local prefix="$1" dir="$2" new missing files
  new="$(added "$dir")"

  [[ -n "$(migrations "$base" "$dir")" ]] || die "No migrations found in $dir on $base"

  missing="$(LC_ALL=C comm -23 <(migrations "$base" "$dir") <(migrations HEAD "$dir"))"
  [[ -z "$missing" ]] || die "$base has migrations this branch doesn't, merge or rebase first:"$'\n'"$missing"

  [[ -n "$new" ]] || return 0

  # Only the last migration can be removed, so ours must all come after main's
  [[ "$(migrations HEAD "$dir" | tail -n "$(wc -l <<< "$new")")" == "$new" ]] \
    || die "Some migrations in $dir are older than the last one on $base, recreate them first:"$'\n'"$new"

  if migrations "$base" "$dir" | grep -qiE "^[0-9]+_${prefix}${name}$"; then
    die "$base already has a migration called ${prefix}${name}"
  fi

  files="$(sed "s#.*#Mnema.Database/$dir/&.cs#" <<< "$new")"
  if xargs grep -nE 'migrationBuilder\.(Sql|InsertData|UpdateData|DeleteData)\(' /dev/null <<< "$files"; then
    echo "Warning: the custom SQL or data changes above won't be in the squashed migration, add them back yourself" >&2
  fi
}

squash() {
  local prefix="$1" dir="$2" context="$3" target new count i
  local ef=(-p Mnema.Database -s Mnema.Server -c "$context")

  target="$(migrations "$base" "$dir" | tail -n 1)"
  new="$(added "$dir")"
  if [[ -z "$new" ]]; then
    echo "==> $prefix: nothing to squash"
    return
  fi
  count="$(($(wc -l <<< "$new")))"

  echo "==> $prefix: squashing $count migration(s) after $target"
  echo "$new"

  dotnet ef database update "$target" "${ef[@]}"
  for ((i = 0; i < count; i++)); do
    dotnet ef migrations remove "${ef[@]}"
  done
  dotnet ef migrations add "$prefix$name" "${ef[@]}" -o "$dir"
}

renamed=false
cleanup() {
  local status=$?
  if $renamed; then perl -pi -e 's/"Postgress"(\s*:)/"Postgres"$1/' "$settings"; fi
  if [[ $status -ne 0 ]] && ${started:-false}; then
    echo "Failed. The databases may be rolled back already. See what changed with: git status" >&2
  fi
}
trap cleanup EXIT

name="${1:-}"
[[ "$name" =~ ^[A-Za-z][A-Za-z0-9_]*$ ]] || die "usage: $0 <name>"

[[ -z "$(git status --porcelain)" ]] || die "There are uncommitted changes, commit or stash them first"

[[ -f "$settings" ]] || die "$settings not found"
grep -qE '"Postgres"[[:space:]]*:' "$settings" || die "No \"Postgres\" connection string in $settings"
grep -qE '"Sqlite"[[:space:]]*:' "$settings" || die "No \"Sqlite\" connection string in $settings"

if [[ "$base" == origin/* ]]; then git fetch --quiet origin "${base#origin/}"; fi

check Postgres Migrations
check Sqlite SqliteMigrations

started=true
squash Postgres Migrations MnemaDataContext

# Sqlite is only used without a Postgres connection string, cleanup changes it back
renamed=true
perl -pi -e 's/"Postgres"(\s*:)/"Postgress"$1/' "$settings"
squash Sqlite SqliteMigrations SqliteMnemaDataContext

echo
echo "Done. Compare the new migrations with the old ones before committing: git diff HEAD -- Mnema.Database"
