#!/usr/bin/env bash
# Toolchain version ranges for host checks. Setup and CI install the exact pins in .mise.toml and
# global.json; a host may select any version inside the range instead.
#
# - .NET: the LTS is a minor channel (10.0), so the range is ~ (any 10.0.x at or above the pin).
#   global.json declares it as rollForward latestFeature, and this file reads it from there.
# - Swift: there is no LTS, and minors change the compiler that this repository pairs with Xcode,
#   so the range is ~ (any 6.4.x at or above the pin).
#
# Keep exact pins where an artifact is tied to one version: the Mac Catalyst NuGet locks (their
# ILLink pack follows the SDK runtime patch), the Swift Android SDK bundle, and image digests.

SWIFT_RANGE_OPERATOR='~'

# Prints "major minor patch" for X.Y or X.Y.Z (Swift prints 6.4 for 6.4.0); fails otherwise.
toolchain_version_parts() {
  [[ "${1:-}" =~ ^([0-9]+)\.([0-9]+)(\.([0-9]+))?$ ]] || return 1
  printf '%s %s %s\n' "${BASH_REMATCH[1]}" "${BASH_REMATCH[2]}" "${BASH_REMATCH[4]:-0}"
}

# toolchain_version_satisfies <operator> <pin> <version>
# Operators: = exact, ^ same major, ~ same minor, band same .NET feature band (patch / 100).
# Every operator except = also requires version >= pin.
toolchain_version_satisfies() {
  local operator="$1" pin version
  pin="$(toolchain_version_parts "$2")" || return 1
  version="$(toolchain_version_parts "$3")" || return 1
  local -a p v
  read -r -a p <<<"$pin"
  read -r -a v <<<"$version"
  case "$operator" in
    =) ((v[0] == p[0] && v[1] == p[1] && v[2] == p[2])) ;;
    ^) ((v[0] == p[0] && (v[1] > p[1] || (v[1] == p[1] && v[2] >= p[2])))) ;;
    \~) ((v[0] == p[0] && v[1] == p[1] && v[2] >= p[2])) ;;
    band) ((v[0] == p[0] && v[1] == p[1] && v[2] / 100 == p[2] / 100 && v[2] >= p[2])) ;;
    *) return 1 ;;
  esac
}

# toolchain_range_text <operator> <pin>: a readable range for error messages.
toolchain_range_text() {
  case "$1" in
    =) printf '%s' "$2" ;;
    band) printf '%s (same feature band)' "$2" ;;
    *) printf '%s%s' "$1" "$2" ;;
  esac
}

# toolchain_first_match <file> <regex with one group>: prints the first capture, in pure Bash so
# callers with a minimal PATH can use it.
toolchain_first_match() {
  local line
  while IFS= read -r line || [[ -n "$line" ]]; do
    if [[ "$line" =~ $2 ]]; then
      printf '%s' "${BASH_REMATCH[1]}"
      return 0
    fi
  done <"$1"
  return 1
}

toolchain_swift_pin() {
  toolchain_first_match "$1/.mise.toml" '^swift = "([0-9][0-9.]*)"$'
}

# toolchain_dotnet_field <root> <version|rollForward>: reads global.json's sdk field with node,
# which every .NET caller already requires.
toolchain_dotnet_field() {
  node -e '
    const sdk = JSON.parse(require("fs").readFileSync(process.argv[1], "utf8")).sdk ?? {};
    const value = sdk[process.argv[2]];
    if (typeof value === "string") process.stdout.write(value);
  ' "$1/global.json" "$2"
}

# Maps global.json rollForward to a range operator; unsupported policies fail closed. The .NET
# default when rollForward is absent is patch.
toolchain_dotnet_operator() {
  local roll_forward
  roll_forward="$(toolchain_dotnet_field "$1" rollForward)" || return 1
  case "${roll_forward:-patch}" in
    disable) printf '=' ;;
    patch | latestPatch) printf 'band' ;;
    feature | latestFeature) printf '~' ;;
    minor | latestMinor) printf '^' ;;
    *) return 1 ;;
  esac
}

toolchain_dotnet_pin() {
  toolchain_dotnet_field "$1" version
}

# toolchain_dotnet_workload_check <root> <selected SDK version>
# A workload set installs only into its own SDK feature band, so a host that resolves workloads
# (macOS and Windows MAUI builds) must stay in the band of global.json's workloadVersion even
# though the SDK range allows later bands. Passes when global.json pins no workload set.
toolchain_dotnet_workload_check() {
  local workload
  workload="$(toolchain_dotnet_field "$1" workloadVersion)" || workload=''
  [[ -z "$workload" ]] && return 0
  toolchain_version_satisfies band "$workload" "$2" || {
    echo "The pinned MAUI workload set $workload requires .NET SDK $(toolchain_range_text band "$workload"); found ${2:-no version}." >&2
    return 1
  }
}

# toolchain_check <swift|dotnet> <repository root> <selected version>
# Prints a reason and fails when the selected version is outside the repository range.
toolchain_check() {
  local tool="$1" root="$2" version="$3" operator pin
  case "$tool" in
    swift)
      operator="$SWIFT_RANGE_OPERATOR"
      pin="$(toolchain_swift_pin "$root")" || pin=''
      ;;
    dotnet)
      operator="$(toolchain_dotnet_operator "$root")" || {
        echo 'global.json declares an unsupported rollForward policy.' >&2
        return 1
      }
      pin="$(toolchain_dotnet_pin "$root")" || pin=''
      ;;
    *) return 1 ;;
  esac
  [[ -n "$pin" ]] || { echo "Could not read the repository $tool pin." >&2; return 1; }
  toolchain_version_satisfies "$operator" "$pin" "$version" || {
    echo "The repository requires $tool $(toolchain_range_text "$operator" "$pin"); found ${version:-no version}." >&2
    return 1
  }
}
