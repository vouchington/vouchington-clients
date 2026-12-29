#!/usr/bin/env bash
set -euo pipefail

# Called only after the first instrumentation on the verified disposable AVD.
# API 35 ApplicationExitInfo includes free-form descriptions and trace paths.
# Keep only numeric fields from the first matching app process line.
exit_info=
if ! exit_info="$(timeout --kill-after=2s 5s adb shell dumpsys activity exit-info ai.voucha.android 2>/dev/null |
  tr -d '\r' |
  sed -En 's/^[[:space:]]*process=ai\.voucha\.android reason=([0-9]{1,10}) \(.*\) subreason=([0-9]{1,10}) \(.*\) status=(-?[0-9]{1,10})$/reason=\1 subreason=\2 status=\3/p' |
  sed -n '1p')"; then
  exit_info=unavailable
fi
printf 'Picker exit history (ai.voucha.android): %s\n' "${exit_info:-no matching record}"
