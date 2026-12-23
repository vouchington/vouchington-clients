#!/usr/bin/env bash
# Stub xcodebuild for resolve-swift-packages tests. STUB_COUNTER counts calls, STUB_FAIL_OUTPUT is
# printed on failing calls, and STUB_FAIL_CALLS is how many initial calls fail.
set -euo pipefail
echo call >> "$STUB_COUNTER"
calls="$(wc -l < "$STUB_COUNTER")"
if [[ "$calls" -le "$STUB_FAIL_CALLS" ]]; then
  echo "$STUB_FAIL_OUTPUT" >&2
  exit 74
fi
echo "resolved"
