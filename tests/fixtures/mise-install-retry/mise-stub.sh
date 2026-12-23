#!/usr/bin/env bash
# Stands in for mise: records each call, fails the first STUB_FAIL_CALLS calls with
# STUB_FAIL_OUTPUT, and writes a partial download as a real failed install would.
set -euo pipefail
echo "$*" >> "$STUB_COUNTER"
calls="$(wc -l < "$STUB_COUNTER" | tr -d ' ')"
mkdir -p "$MISE_DATA_DIR/downloads/swift/6.4.2"
if (( calls <= STUB_FAIL_CALLS )); then
  echo partial > "$MISE_DATA_DIR/downloads/swift/6.4.2/swift-6.4.2-RELEASE-osx.pkg"
  echo "$STUB_FAIL_OUTPUT" >&2
  exit 1
fi
[[ ! -e "$MISE_DATA_DIR/downloads/swift/6.4.2/swift-6.4.2-RELEASE-osx.pkg" ]] || {
  echo "stale download was not removed" >&2
  exit 3
}
