#!/usr/bin/env bash
set -euo pipefail

if [[ "$#" -lt 1 ]]; then
  echo "Usage: $0 run|verify-artifact <apk-directory> <revision> | verify-native-abi <apk> | verify-instrumentation-output <file>" >&2
  exit 64
fi

fail() {
  echo "$1" >&2
  exit 1
}

verify_artifact() {
  local apk_dir="$1"
  local expected_revision="$2"
  [[ "$expected_revision" =~ ^[0-9a-f]{40}$ ]] || fail "Invalid candidate revision"
  [[ -f "$apk_dir/app-debug.apk" && ! -L "$apk_dir/app-debug.apk" ]] || fail "Invalid app APK"
  [[ -f "$apk_dir/app-debug-androidTest.apk" && ! -L "$apk_dir/app-debug-androidTest.apk" ]] || fail "Invalid instrumentation APK"
  [[ -f "$apk_dir/candidate-revision.txt" && ! -L "$apk_dir/candidate-revision.txt" ]] || fail "Invalid candidate revision file"
  [[ "$(cat "$apk_dir/candidate-revision.txt")" == "$expected_revision" ]] || fail "Candidate revision mismatch"
  [[ -f "$apk_dir/sha256sums.txt" && ! -L "$apk_dir/sha256sums.txt" ]] || fail "Invalid APK checksum file"
  [[ "$(awk '{ print $2 }' "$apk_dir/sha256sums.txt")" == $'app-debug.apk\napp-debug-androidTest.apk' ]] || fail "APK checksum file list mismatch"
  (cd "$apk_dir" && sha256sum --check --strict --status sha256sums.txt) || fail "APK checksum mismatch"
}

verify_instrumentation_output() {
  local output="$1"
  grep -Eq '^OK \(1 test\)$' <<<"$output" &&
    grep -Eq '^INSTRUMENTATION_CODE: -1$' <<<"$output"
}

verify_native_abi() {
  local app_apk="$1"
  [[ -f "$app_apk" && ! -L "$app_apk" ]] || fail "Invalid app APK"
  local apk_entries
  apk_entries="$(unzip -Z1 "$app_apk")" || fail "Cannot list app APK native libraries"
  local required_library
  for required_library in libSkipAndroidBridge.so libSwiftJNI.so libVouchaAndroid.so; do
    grep -Fxq "lib/arm64-v8a/$required_library" <<<"$apk_entries" ||
      fail "Candidate app APK lacks ARM64 $required_library"
  done
  local entry
  while IFS= read -r entry; do
    if [[ "$entry" =~ ^lib/([^/]+)/[^/]+[.]so$ && "${BASH_REMATCH[1]}" != arm64-v8a ]]; then
      fail "Candidate app APK advertises unsupported native ABI ${BASH_REMATCH[1]}"
    fi
  done <<<"$apk_entries"
}

mode="$1"
shift
if [[ "$mode" == verify-instrumentation-output ]]; then
  [[ "$#" -eq 1 && -f "$1" ]] || fail "Expected one instrumentation output file"
  verify_instrumentation_output "$(tr -d '\r' < "$1")" || fail "Instrumentation did not report one successful test"
  exit 0
fi
if [[ "$mode" == verify-native-abi ]]; then
  [[ "$#" -eq 1 ]] || fail "Expected one app APK"
  verify_native_abi "$1"
  exit 0
fi
[[ "$mode" == run || "$mode" == verify-artifact ]] || fail "Unknown cookie restart mode"
[[ "$#" -eq 2 ]] || fail "Expected APK directory and candidate revision"
apk_dir="$1"
expected_revision="$2"
verify_artifact "$apk_dir" "$expected_revision"
if [[ "$mode" == verify-artifact ]]; then
  exit 0
fi
verify_native_abi "$apk_dir/app-debug.apk"

aapt="${ANDROID_HOME:?ANDROID_HOME is required}/build-tools/36.0.0/aapt"
[[ -x "$aapt" ]]
app_id="$("$aapt" dump badging "$apk_dir/app-debug.apk" | sed -n "s/^package: name='\([^']*\)'.*/\1/p")"
test_id="$("$aapt" dump badging "$apk_dir/app-debug-androidTest.apk" | sed -n "s/^package: name='\([^']*\)'.*/\1/p")"
[[ "$app_id" == ai.voucha.android && "$test_id" == ai.voucha.android.test ]] || {
  echo "Unexpected Android app or test package identity" >&2
  exit 1
}
avd_name="voucha-cookie-restart-${GITHUB_RUN_ID:-local}-$$"
emulator_pid=
emulator_log="${RUNNER_TEMP:-/tmp}/voucha-cookie-emulator.log"
# shellcheck source=swift-clients/apps/android/tooling/stop-owned-emulator.sh
source "$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)/stop-owned-emulator.sh"
trap cookie_emulator_cleanup EXIT

[[ -c /dev/kvm && -r /dev/kvm && -w /dev/kvm ]] || {
  echo "Android emulator hardware acceleration is unavailable" >&2
  exit 1
}
script_dir="$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)"
emulator_binary="$(bash "$script_dir/resolve-emulator-binary.sh")"
devices="$(adb devices | awk 'NR > 1 && NF { print $1 }')"
[[ -z "$devices" ]] ||
  fail "The disposable Android test requires an empty device list"
echo no | avdmanager create avd -n "$avd_name" -k 'system-images;android-35;google_apis;x86_64'
echo 'Android AVD creation completed; probing the selected SDK emulator executable'
emulator_version="$(bash "$script_dir/probe-emulator-version.sh" "$emulator_binary" \
  "${RUNNER_TEMP:-/tmp}/voucha-cookie-emulator-failure-tail.log")"
"$emulator_binary" -avd "$avd_name" -no-window -no-audio -no-boot-anim \
  -gpu swiftshader_indirect -no-snapshot -accel on -memory 2048 -cores 2 \
  >"$emulator_log" 2>&1 &
emulator_pid=$!

timeout 120s adb wait-for-device
booted=0
for _ in {1..90}; do
  if [[ "$(adb shell getprop sys.boot_completed | tr -d '\r')" == 1 ]]; then
    booted=1
    break
  fi
  sleep 2
done
[[ "$booted" == 1 ]] || {
  echo "Android emulator did not finish booting" >&2
  exit 1
}
sdk_level="$(adb shell getprop ro.build.version.sdk | tr -d '\r')"
build_fingerprint="$(adb shell getprop ro.build.fingerprint | tr -d '\r')"
abis="$(adb shell getprop ro.product.cpu.abilist | tr -d '\r')"
native_bridge="$(adb shell getprop ro.dalvik.vm.native.bridge | tr -d '\r')"
{
  printf 'Candidate revision: %s\n' "$expected_revision"
  printf 'Emulator version: %s\n' "$emulator_version"
  printf 'Android build fingerprint: %s\n' "$build_fingerprint"
  printf 'Android API: %s\n' "$sdk_level"
  printf 'Android ABIs: %s\n' "$abis"
  printf 'Android native bridge: %s\n' "$native_bridge"
} | tee "${RUNNER_TEMP:-/tmp}/voucha-cookie-runtime.txt"
[[ -n "$emulator_version" && -n "$build_fingerprint" ]] || {
  echo "Android emulator runtime identity is missing" >&2
  exit 1
}
[[ "$sdk_level" == 35 ]] || {
  echo "Android emulator did not boot the required API 35 image" >&2
  exit 1
}
[[ ",$abis," == *,arm64-v8a,* ]] || {
  echo "Android image cannot execute the candidate ARM64 app" >&2
  exit 1
}
[[ -n "$native_bridge" && "$native_bridge" != 0 ]] || {
  echo "Android image has no ARM native bridge" >&2
  exit 1
}

serial="$(adb get-serialno | tr -d '\r')"
[[ "$serial" =~ ^emulator-[0-9]+$ ]] || fail "Expected the disposable Android emulator"
export ANDROID_SERIAL="$serial"
running_avd="$(adb emu avd name | tr -d '\r' | sed -n '1p')"
[[ "$running_avd" == "$avd_name" ]] ||
  fail "Unexpected Android virtual device"
adb install "$apk_dir/app-debug.apk"
adb install "$apk_dir/app-debug-androidTest.apk"
adb shell pm path "$app_id" | grep -q '^package:'
adb shell pm list instrumentation | grep -Fq "$test_id/androidx.test.runner.AndroidJUnitRunner (target=$app_id)"

invoke_method() {
  if [[ "$1" == AvatarPickerSystemTest#* ]]; then
    adb shell am instrument -w -r -e class "voucha.android.$1" -e vouchaDisposableAvd true \
      "$test_id/androidx.test.runner.AndroidJUnitRunner"
  else
    bash "$script_dir/invoke-cookie-instrumentation.sh" "$test_id" "$1"
  fi
}

run_method() {
  local test_case="$1"
  local output
  if ! output="$(invoke_method "$test_case" | tr -d '\r')"; then
    printf '%s\n' "$output" >&2
    echo "Android instrumentation did not complete: $test_case" >&2
    return 1
  fi
  if ! verify_instrumentation_output "$output"; then
    printf '%s\n' "$output" >&2
    echo "Android encrypted storage restart phase failed: $test_case" >&2
    return 1
  fi
  if [[ "$test_case" == PendingTurnStoreBridgeRestartTest#measureCapacityAfterRestart ]]; then
    local sample
    sample="$(sed -n 's/^INSTRUMENTATION_STATUS: pendingTurnSample=//p' <<<"$output")"
    [[ "$sample" =~ ^restored=[0-9]+[[:space:]]encrypted=[0-9]+,[0-9]+$ ]] ||
      fail "Missing Android pending-turn capacity measurement"
    printf 'Android pending-turn sample (bytes): %s\n' "$sample" | tee -a "${RUNNER_TEMP:-/tmp}/voucha-cookie-runtime.txt"
  fi
  printf 'Android encrypted storage restart phase passed: %s\n' "$test_case"
}

adb shell wm dismiss-keyguard
if ! run_method AvatarPickerSystemTest#systemBackCompletesTheAttachedPicker; then
  bash "$script_dir/report-picker-exit.sh" | tee -a "${RUNNER_TEMP:-/tmp}/voucha-cookie-runtime.txt" >&2 || true
  exit 1
fi
adb shell am force-stop "$app_id"

run_method CookieSnapshotBridgeRestartTest#seedCheckedEntries
adb shell am force-stop "$app_id"
run_method CookieSnapshotBridgeRestartTest#readEntriesAfterRestart
adb shell am force-stop "$app_id"
run_method CookieSnapshotBridgeRestartTest#removeOnlyCookieWithCheckedCommit
adb shell am force-stop "$app_id"
run_method CookieSnapshotBridgeRestartTest#readRemovalAfterRestart
adb shell am force-stop "$app_id"
run_method PendingTurnStoreBridgeRestartTest#seedCheckedOwnerRecords
adb shell am force-stop "$app_id"
run_method PendingTurnStoreBridgeRestartTest#readExactRecordsAfterRestart
adb shell am force-stop "$app_id"
run_method PendingTurnStoreBridgeRestartTest#deleteOnlyMatchingOwnerRecord
adb shell am force-stop "$app_id"
run_method PendingTurnStoreBridgeRestartTest#readTargetedDeletionAfterRestart

run_method PendingTurnStoreBridgeRestartTest#loseOwnerKeyBeforeRestart
adb shell am force-stop "$app_id"
run_method PendingTurnStoreBridgeRestartTest#requireDiscardAfterKeyLoss

run_method PendingTurnStoreBridgeRestartTest#saveCapacitySample
adb shell am force-stop "$app_id"
run_method PendingTurnStoreBridgeRestartTest#measureCapacityAfterRestart

run_method AvatarPickerBridgeTest#selectedBytesAndBoundedThumbnail
run_method AvatarPickerBridgeTest#orientedPreviewPreservesCameraBytes
run_method AvatarPickerBridgeTest#invalidAndOversizedSelections
run_method AvatarPickerBridgeTest#cancelAndDetachDiscardLateResults

run_method PendingTurnStoreFaultTest#saveFailureRequiresCheckedRetry
run_method PendingTurnStoreFaultTest#deletionFailureRequiresCheckedRetry
run_method PendingTurnStoreFaultTest#incompleteDiscardFencesRecordsUntilRetry
