#!/usr/bin/env bash
# Copies Kavita's parser over the vendored copy in Mnema.Services/Parsing/Kavita, records the commit, then builds and
# runs the tests. Usage: scripts/sync-kavita-parser.sh [path to Kavita checkout] (default: ../Kareadita/Kavita)
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
kavita="$(cd "${1:-$root/../Kareadita/Kavita}" && pwd)"
src="$kavita/Kavita.Services/Scanner/Parser.cs"
dst="$root/Mnema.Services/Parsing/Kavita"

[ -f "$src" ] || { echo "No parser at $src" >&2; exit 1; }

cp "$src" "$dst/Parser.cs"
commit="$(git -C "$kavita" rev-parse HEAD)"
echo "$commit" > "$dst/UPSTREAM"
echo "Copied Parser.cs from Kavita $(git -C "$kavita" log -1 --format='%h %s' "$commit")"

git -C "$root" --no-pager diff --stat -- "$dst"

dotnet build "$root/Mnema.Services" -v q
dotnet test "$root/Mnema.Tests" -v q
