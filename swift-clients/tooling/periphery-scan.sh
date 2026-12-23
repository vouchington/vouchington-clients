#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(git -C "$SCRIPT_DIR" rev-parse --show-toplevel)"

cd "$ROOT_DIR"
PROJECT="swift-clients/apps/macOS/Voucha.xcodeproj"
BUILD_PATH="$ROOT_DIR/swift-clients/apps/macOS/.build/periphery-index"
# CI restores the pinned clones with the resolve-swift-packages action and passes them in, so the
# scan never fetches packages. A local run resolves into the checkout as before.
CLONES_DIR="${SWIFT_PACKAGE_CLONES:-$ROOT_DIR/swift-clients/apps/macOS/.build/SourcePackages}"
RESOLUTION_FLAGS=()
if [[ -n "${SWIFT_PACKAGE_CLONES:-}" ]]; then
  RESOLUTION_FLAGS=(-disableAutomaticPackageResolution)
fi
INDEX_STORE="$BUILD_PATH/Index.noindex/DataStore"

# Use the app entry point without compiling DEBUG-only UI-test hooks. A Debug
# configuration keeps release signing and Turnstile configuration out of the scan.
rm -rf -- "$BUILD_PATH"
bash "$SCRIPT_DIR/generate.sh" macOS
xcodebuild -project "$PROJECT" -scheme Voucha -configuration Debug -destination 'platform=macOS' \
  -derivedDataPath "$BUILD_PATH" -clonedSourcePackagesDirPath "$CLONES_DIR" \
  ${RESOLUTION_FLAGS[@]+"${RESOLUTION_FLAGS[@]}"} -onlyUsePackageVersionsFromResolvedFile -disablePackageRepositoryCache \
  build COMPILER_INDEX_STORE_ENABLE=YES CODE_SIGNING_ALLOWED=NO SWIFT_ACTIVE_COMPILATION_CONDITIONS=

periphery scan --config swift-clients/.periphery.yml --project "$PROJECT" --schemes Voucha \
  --skip-schemes-validation --skip-build --strict --index-store-path "$INDEX_STORE"
