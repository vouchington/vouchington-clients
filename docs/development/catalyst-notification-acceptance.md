# Catalyst notification acceptance

The required Debug Mac2 session starts the real app shell with the pinned identity and
email-preference fixtures. It waits for the fixture identity in the Session UI and opens
`voucha://my/notification-settings` through the platform's deep-link handler.

The session clicks the engagement and moderation switches, opens the news, community, cadence, and
timezone pickers, and drives the native wheel and confirmation for each. It clicks a visible
Saturday button when the cadence exposes selected days, then changes the hour in the native time
control. Each gesture must persist exactly one PATCH containing its API field. Every PATCH carries
contiguous before/after snapshots of all eight preferences. Turning moderation off and back on
must hide and restore the applied schedule and retain the previously edited values.

The session leaves through `voucha://my/preferences` and requires the applied-route audit to show
departure before reopening notification settings. It requires an exposed heading and one successful
focus dispatch followed by exactly one announcement matching the generated localization key
`native.dotnet.settings.notificationSettingsOpened` for each canonical activation. These are native
accessibility dispatches. Observing VoiceOver's focused element and completed speech remains separate
acceptance evidence.

The applied-control audit compares the selections in all eight MAUI controls with the latest
persisted values after editing and after reopening. It reads schedule and weekday visibility from
the controls and their ancestors.

## Hosted evidence gate

The Debug-only app audit writes `result.json.app.json` beside the Mac2 result. CI independently
validates both reports against the native revision and the pinned producer inputs. The
[evidence validator](../../scripts/catalyst-notification-evidence.mjs) defines the schema version
and scope in `context` and lists the required checks in `notificationChecks`. Manual acceptance
remains necessary because dispatch alone cannot establish VoiceOver focus or speech completion.
Missing prerequisites, wrong values, duplicate PATCHes or announcements, and deadline overruns
fail the lane.

In [run 46828667714](https://github.com/vouchington/vouchington-clients/actions/runs/46828667714),
scrolling the news-digest wheel saved the selection while the sheet was still open. XCTest located
Done, then timed out resolving the button for the click. On Mac Catalyst, the four notification
pickers now use MAUI's `WhenFinished` update mode to keep scrolling from triggering saves. The
driver resolves the wheel and the first matching Done button, requires zero new PATCHes before
clicking Done, and waits for the persisted PATCH and settled controls before the next gesture.

The [Mac2 session driver](../../dotnet-clients/tooling/catalyst-gui-notification-session.mjs)
sets the overall deadline with `timeoutMs` and caps the mutation phase with `beginPhase('mutations', …)`.
The [`dotnet-catalyst-gui` job](../../.github/workflows/native-dotnet-apps.yml) sets `timeout-minutes`
on the step that launches both sessions.

### Reading a timezone failure

In the Debug fixture, `result.json.app.json` records the native timezone wheel’s zero-based
row in `pickerEvents` on focus and loss of focus. A `wheel-before-rebind` event records the
row just before the app replaces the list while the picker has focus. The saved zone starts
at row 0. A null row means UIKit state was unavailable.

After one swipe the driver waits for `wheel-ready` from the current sheet. This Debug event
records the new timezone once UIKit and MAUI’s `PickerSource.SelectedIndex` agree on a changed row.
[MAUI’s Done action](https://github.com/dotnet/maui/blob/10.0.20/src/Core/src/Handlers/Picker/PickerHandler.iOS.cs#L187-L216)
commits that source index. The driver requires the PATCH to match the reported timezone and
keeps the existing phase and session deadlines. A missing signal fails before confirmation.

While the sheet is open, `wheel-motion` events record how the wheel is moving, UIKit's row and
the row MAUI would commit (`selected`), sampled every 100 ms and written when the state changes.
Read the last one before a missing `wheel-ready`:

| Last `wheel-motion`                            | Meaning                                                  |
| ---------------------------------------------- | -------------------------------------------------------- |
| `motion=rest`, `row` differs from `selected`   | No report from UIKit or recovery; Done saves the old row |
| `motion=held`, `dragging` or `slowing`         | The gesture never finished                               |
| `motion=rest`, `row` and `selected` both start | The wheel did not move, or returned to its starting row  |

When UIKit does not report a row the wheel moved to and stopped on, `ShownRowPickerHandler`
reports it. The log then has a `motion=rest` event with two different rows, followed by one where
they match. If the first is still the last event, that recovery did not run.

Compare these samples with MAUI’s `selected` and `closed` values. A different row at loss of
focus with an unchanged commit points to the handoff on Done. Two zeroes cannot distinguish
a missed swipe from a wheel that returned to its starting row, but a `held` or `slowing` event
between them can. The samples add no Mac2 commands.
The persisted PATCH and reopened controls still determine whether the gesture passed.

## Local verification

Run `pnpm run contracts:pull`, export its printed `VOUCHA_CONTRACT_ROOT`, run
`pnpm run quality:check`, and use the native changed-file planners. Run App.Tests in Debug as well
as Release when validating the fixture audit. The real launch lane uses the pinned Xcode toolchain.
Protocol doubles and rendered App.Tests can verify the driver and audit contracts. The hosted Mac2
session supplies the evidence of native interaction.

## Cached Settings routing regression

Run [43188316323](https://github.com/vouchington/vouchington-clients/actions/runs/43188316323)
accepted the outbound URL, but its audit retained one notification activation and an active route.
The uploaded diagnostics contained the three switch PATCHes and startup navigation confirmation,
with no screenshots or hierarchy capture. An accepted OS URL command alone does not establish that
the destination was applied.

The route-application defect was in AppShell's cached-page enumeration. MAUI 10.0.20 stores a
`ContentTemplate`-created page in its shell content cache, exposed by `IShellContentController.Page`;
`ShellContent.Content` remains null. Reading `Content` missed the displayed Settings page, so a new
match was queued for creation while navigation reused the existing page without applying the match.
Startup preflight had masked this by applying its initial notification match directly.

Enumeration now reads the instantiated controller page without creating an unvisited template.
The App regression exercises the real MAUI template cache, production settings-route helper, and
production notification focus method; it verifies that the ordinary Settings route hides the
notification section and records audit departure. The GUI still sends the real outbound URL and
requires the departure audit before returning; no synthetic route or audit mutation is substituted.

The first deep link from the Session page also exercises a cold Settings page. In
[run 46822333828](https://github.com/vouchington/vouchington-clients/actions/runs/46822333828), the
link opened Settings and the preference load stalled before activation. MAUI can call
`OnAppearing` before attaching the scroll handler. Replaying a queued scroll replaces the
completion source and leaves the original await unresolved. A cold page starts at the top and
loads preferences without requesting that scroll. An attached page still scrolls the section
into view before focusing the heading.
