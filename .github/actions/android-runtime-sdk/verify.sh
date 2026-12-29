#!/usr/bin/env bash
set -euo pipefail

cd "${ANDROID_HOME:?}"
tools="$ANDROID_HOME/cmdline-tools/22.0/bin"
image=system-images/android-35/google_apis/x86_64
manifest=.runtime-sha256
[[ -x "$tools/avdmanager" && -x platform-tools/adb && -x build-tools/36.0.0/aapt ]]
[[ -s platforms/android-35/android.jar && -s "$image/system.img" && -s "$image/ramdisk.img" ]]
[[ -x emulator/emulator && -x emulator/qemu/linux-x86_64/qemu-system-x86_64 ]]

# Package metadata alone cannot detect a truncated disk image or missing shared library.
# Check the inventory from the main build before executing any restored tools.
if [[ "$HIT" == true ]]; then
  sha256sum -c "$manifest" > /dev/null
fi
installed="$("$tools/sdkmanager" --list_installed | awk -F'|' '{ gsub(/[[:space:]]/, "", $1); print $1 }')"
for package in $PACKAGES; do
  grep -Fxq -- "$package" <<<"$installed" ||
    { echo "::error::Missing Android SDK package $package" >&2; exit 1; }
done
if [[ "$HIT" != true && "$GITHUB_EVENT_NAME" == push && "$GITHUB_REF" == refs/heads/main ]]; then
  find cmdline-tools build-tools platform-tools platforms system-images emulator \
    -type f -exec sha256sum {} + > "$manifest"
fi
printf '%s\n' "$tools" "$ANDROID_HOME/platform-tools" >> "$GITHUB_PATH"
