#!/usr/bin/env bash
# Install one pinned mise tool into MISE_DATA_DIR.
# When pkgutil cannot unarchive the Swift toolchain .pkg, the download was corrupt or truncated
# (#1006): delete it and install once more. Any other failure fails at once.
set -euo pipefail

tool="$1"
version="$2"
[[ "$version" =~ ^[0-9]+[.][0-9]+[.][0-9]+$ ]] || {
  echo "invalid $tool pin: $version" >&2
  exit 2
}
data="${MISE_DATA_DIR:?MISE_DATA_DIR must be set}"
log="$(mktemp)"
trap 'rm -f -- "$log"' EXIT

if mise install "$tool@$version" 2>&1 | tee "$log"; then
  exit 0
fi
if [[ "$tool" != swift ]] || ! grep -q 'Could not unarchive' "$log"; then
  exit 1
fi
echo "::warning::The Swift $version toolchain download was corrupt; downloading it once more."
rm -rf -- "$data/downloads/swift/$version" "$data/installs/swift/$version"
mise install "$tool@$version"
