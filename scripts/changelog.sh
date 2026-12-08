#!/usr/bin/env bash
# Combine the Added / Changed / Fixed entries of every PR merged since a commit
# into one changelog, in the same format .github/workflows/pr_body.yml writes.
#
# Usage: scripts/changelog.sh <commit> [base-branch] [--refs]
#   <commit>       PRs merged after this commit are included (the commit itself is not)
#   [base-branch]  only PRs merged into this branch (default: main)
#   --refs         append "(#123)" to every entry
#
# Requires: gh (authenticated). Runs against the repo of the current directory,
# or set GH_REPO=owner/repo.
set -euo pipefail

refs=false
args=()
for a in "$@"; do
  case "$a" in
    --refs) refs=true ;;
    -h|--help) sed -n '2,12p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) args+=("$a") ;;
  esac
done

if [[ ${#args[@]} -lt 1 ]]; then
  echo "usage: $0 <commit> [base-branch] [--refs]" >&2
  exit 1
fi

commit="${args[0]}"
base="${args[1]:-main}"

# Resolve the commit on GitHub, so a local fetch isn't needed.
read -r sha since < <(gh api "repos/{owner}/{repo}/commits/$commit" \
  --jq '"\(.sha) \(.commit.committer.date)"')

# Every PR merged into <base> after that commit, oldest first. Each body line
# like "* Fixed: something" (or "- Fixed: ...") becomes "Fixed<TAB>something<TAB>#123".
entries=$(gh pr list --state merged --base "$base" --limit 1000 \
  --search "merged:>$since" \
  --json number,body,mergedAt,mergeCommit \
  --jq "
    map(select(.mergeCommit.oid != \"$sha\"))
    | sort_by(.mergedAt)[]
    | .number as \$n
    | (.body // \"\") | split(\"\n\")[]
    | capture(\"^\\\\s*[*-]\\\\s*(?<kind>Added|Changed|Fixed):\\\\s*(?<text>.*?)\\\\s*\$\")
    | select(.text != \"\")
    | \"\(.kind)\t\(.text)\t#\(\$n)\"
  ")

if [[ -z "$entries" ]]; then
  echo "No Added/Changed/Fixed entries in PRs merged into $base since ${sha:0:7}." >&2
  exit 0
fi

for kind in Added Changed Fixed; do
  section=$(awk -F'\t' -v k="$kind" -v refs="$refs" '
    $1 == k && !seen[$2]++ {
      printf "* %s: %s%s\n", k, $2, (refs == "true" ? " (" $3 ")" : "")
    }' <<<"$entries")
  if [[ -n "$section" ]]; then
    printf '# **%s**\n%s\n\n' "$kind" "$section"
  fi
done
