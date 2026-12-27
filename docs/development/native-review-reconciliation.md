# Native review reconciliation

A successful request to start an AI review only confirms admission. A refresh reads the
existing work. Sending the request again can start a second run, even when the text is identical.

## Disputes

Keep the admitted run ID with its account, dispute and draft. Compare it with the saved
draft's run ID before showing the result. A successful read for a different run cannot
complete this one. A failed first read leaves the original request pending. The dispute
read can lose sight of a superseded run, so the app cannot infer failure from its absence.
The pending state lives in memory and does not survive an app restart.

The [Swift exact-run tests](../../swift-clients/ui/Tests/VouchaUITests/ReviewDisputesExactRunTests.swift)
exercise reconciliation. The [Swift surface tests](../../swift-clients/ui/Tests/VouchaUITests/ReviewDisputesSurfaceTests.swift)
distinguish the staff list, detail, immutable claim, editable drafts and denied views.
The [.NET page tests](../../dotnet-clients/tests/Voucha.Client.App.Tests/ModerationDisputesPageTests.cs)
cover the status label and the refresh action on a reopened pending card.

## Copyright review boundaries

The four staff workflows in [#397](https://github.com/vouchington/vouchington-clients/issues/397)
have different identities. The following reads are relative to `/api/v1` and refer to the
[producer contract](../contracts.md) at `b744b56b9aa429dee17745eed7d7f0169db46acc`.
The first three use `GET /copyright-notices/review-queue`. Keep the notice and the nested
item together when comparing reads. Changing accounts invalidates the whole comparison.

| Workflow                    | What identifies the work                                        | What a refresh can establish                                                                                                                                |
| --------------------------- | --------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Form screening              | Form intake ID and screening attempt ID                         | Read the matching attempt's pending, completed or failed state. The staff review records a human decision separately.                                       |
| Appeal recommendation       | Appeal submission ID and AI run ID                              | Read the matching run status and the saved recommendation. The recommendation has its own ID. A new recommendation alone cannot identify the requested run. |
| Submission guidance         | Counter-notice or legal-hold submission and its AI run ID       | Keep each submission's guidance with its own run. A result for the other submission type cannot complete it.                                                |
| Email intake recommendation | Intake ID and AI run ID from `GET /copyright-email-intakes/:id` | The queue's recommendation ID alone cannot establish run status. Use the detail read and keep the saved recommendation ID separate from the run ID.         |

These staff projections do not grant a member access to recommendations, rationales or email
content. A missing result, a newer attempt, or an item absent from one queue page cannot tell
the client that a particular run failed. Where the admission response gives the client no
identity to match, the queue can describe current state only. No client timer, timestamp or
text comparison can supply that missing identity.
