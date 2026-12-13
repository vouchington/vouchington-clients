#!/usr/bin/env bash
# Run via tooling/harness.sh --exec after restoring the portable solution.
set -euo pipefail
export LC_ALL=C DOTNET_CLI_UI_LANGUAGE=en
fixture="$(cd "$(dirname "$0")" && pwd)"
for project in Core App; do
  output="$("$VOUCHA_DOTNET_HOST" msbuild "$fixture/../../../src/Voucha.Client.Core" -t:ProbeHttpRules -v:q -p:Configuration=Release \
    -p:ProbeProject="$project" -p:CustomAfterMicrosoftCommonTargets="$fixture/Probe.targets")" || {
    printf '%s\n' "$output" >&2
    exit 1
  }
  expected=(
    'Voucha.Client.App.Pages->System.Net.Http'
    'Voucha.Client.App.Pages->System.Net.Http.Headers'
    'Voucha.Client.Core.ApiExtra->System.Net.Http.Headers'
  )
  if [[ "$project" == App ]]; then
    expected+=(
      'Voucha.Client.Core.Agent.Nested->System.Net.Http'
      'Voucha.Client.Core.Agent.Nested->System.Net.Http.Headers'
      'Voucha.Client.Core.Api->System.Net.Http'
      'Voucha.Client.Core.Api->System.Net.Http.Headers'
    )
  fi
  diff -u <(printf '%s\n' "${expected[@]}" | sort) \
    <(sed -n 's/.*NSDEPCOP01: Illegal namespace reference: \([^ ]*\) .*/\1/p' <<<"$output" | sort)
done
