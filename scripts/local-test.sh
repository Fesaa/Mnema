#!/usr/bin/env bash
set -euo pipefail

RID="${1:-osx-arm64}"
ARCHIVE="mnema-${RID}.tar.gz"

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

cleanup() {
  cd "$ROOT/_output" 2>/dev/null || return 0
  rm -rf Mnema "$ARCHIVE"
}

trap cleanup EXIT

# Everything runs inside main, and the script exits right after it, so bash has read the
# whole script before executing. Editing this file mid-run can't corrupt the run.
main() {
  BUILD_SERVER_RIDS="Stable=${RID}" kavita-releasetools run --config local-release.yaml

  cd _output
  tar xvf "$ARCHIVE"
  cd Mnema

  # Seed the Mangabaka database and index from the dev config so they aren't downloaded and rebuilt.
  # -c clones on APFS (instant, no extra disk); other platforms fall back to a plain copy
  DEV_CONFIG="$ROOT/Mnema.Server/config"
  if [[ -f "$DEV_CONFIG/Mnema.Metadata.Mangabaka.V2.db" && -d "$DEV_CONFIG/Mnema.Metadata.Mangabaka.Lucene" ]]; then
    CP_FLAGS=(-R)
    [[ "$(uname)" == "Darwin" ]] && CP_FLAGS=(-Rc)
    mkdir -p config/persistent
    cp "${CP_FLAGS[@]}" "$DEV_CONFIG/Mnema.Metadata.Mangabaka.V2.db" "$DEV_CONFIG/Mnema.Metadata.Mangabaka.Lucene" config/persistent/
    # Without the checksum the same dump is downloaded again on the next refresh
    if [[ -f "$DEV_CONFIG/Mnema.Metadata.Mangabaka.V2.db.sha256" ]]; then
      cp "$DEV_CONFIG/Mnema.Metadata.Mangabaka.V2.db.sha256" config/persistent/
    fi
  else
    echo "No dev Mangabaka database found in $DEV_CONFIG, Mnema will download it"
  fi

  if [[ "$(uname)" == "Darwin" ]]; then
    xattr -r -d com.apple.quarantine Mnema
  fi
  NoAuthentication=True ./Mnema
}

main "$@"
exit
