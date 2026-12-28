# macOS unsigned archive and DMG check

`release-macos-unsigned.yml` runs by manual dispatch and on pull requests that change a packaging input: the macOS
`Info.plist`, `project.yml`, entitlements, privacy manifest, export options, or `Resources/`; the
`core` and `ui` package manifests and `Package.resolved` files; `generate.sh`; the Turnstile
release-key tooling and configuration resolver; this workflow; or the Sentry symbol workflow. Ordinary Swift source changes
skip it because the macOS app smoke build in `native-apple-apps.yml` covers them. It has no
release-tag or merge-queue trigger, and the required checks are `validate` and `Tests`, so skipping
it never blocks a merge.
It generates the macOS project, archives a Release app with code signing disabled, exports
the archive with Xcode's `mac-application` Copy App method, and assembles and verifies a DMG.
The build number is `<GitHub run number>.<attempt>.0` in `CFBundleVersion`, checked in the
archive and export. The archive passes `ARCHS=arm64` and `EXCLUDED_ARCHS=x86_64`, and both
the archived and exported executables must report only `arm64` from `lipo -archs`. A measured
universal archive spent the extra time compiling the x86_64 slice and put the full job over
ten minutes; the arm64 slice keeps the same export, version, signature, DMG, verification,
checksum, and upload checks. The workflow fails if the first two components exceed Apple's 4-digit
and 2-digit limits. This counter is specific to the macOS workflow; rerunning an older run
does not imply a globally increasing build number. The CI artifact is
named `macos-unsigned-ci-*` and the image is `Voucha-UNSIGNED-CI.dmg`.
The image contains `Vouchington.app`. Its executable is `Vouchington`, while the Swift module
and Xcode scheme remain `Voucha`.

This artifact is build evidence only. It has no Developer ID signature or notarization ticket.
Xcode may leave an ad hoc linker signature on the executable even when code signing is disabled;
the workflow accepts only that no-team signature or no signature at all. Do not publish it
as a direct download or submit it to the Mac App Store. A release path still needs separate
Developer ID signing, notarization, stapling, Gatekeeper validation, and Mac App Store signing
and submission with the corresponding accounts and app records.

Apple documents [Copy App as an unsigned macOS export](https://developer.apple.com/documentation/xcode/distributing-your-app-for-beta-testing-and-releases)
and [DMG as a direct-distribution container](https://developer.apple.com/documentation/xcode/packaging-mac-software-for-distribution).
The exact export method is listed by `xcodebuild -help` on the selected Xcode installation.

## Archived configuration

The unsigned job compiles the app's Swift `AppConfig` and Turnstile policy on the host.
It checks the archived Info.plist and resolves the production API URL and the explicit
example site key with an empty runtime environment. Both raw and resolved values must
match. The check does not launch the archived binary. A release owner still needs to
supply the approved public key and verify that build before distribution.
