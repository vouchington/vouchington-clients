@testable import VouchaAPI

let moderationIntegrityEndpointFixtureCoverage: [String: Endpoint] = [
    "native.moderation.report-integrity.default": Endpoint.reportIntegrityFlags(),
    "native.moderation.report-integrity.pending": Endpoint.reportIntegrityFlags(status: .pending),
    "native.moderation.report-integrity.resolved": Endpoint.reportIntegrityFlags(status: .resolved),
    "native.moderation.report-integrity.resolution.dismissed": Endpoint.dismissReportIntegrityFlag(
        id: "report-flag-1"
    ),
    "native.moderation.report-integrity.penalty": Endpoint.applyReportIntegrityPenalty(flagId: "report-flag-1"),
    "native.moderation.report-integrity.penalties.default": Endpoint.reportIntegrityPenalties(),
    "native.moderation.report-integrity.penalties.active": Endpoint.reportIntegrityPenalties(status: .active),
    "native.moderation.report-integrity.penalties.revoked": Endpoint.reportIntegrityPenalties(status: .revoked),
    "native.moderation.report-integrity.penalties.all": Endpoint.reportIntegrityPenalties(),
    "native.moderation.report-integrity.penalties.page-2": Endpoint.reportIntegrityPenalties(
        status: .active,
        after: reportPenaltyPageCursor
    ),
    "native.moderation.report-integrity.penalties.get": Endpoint.reportIntegrityPenalty(
        id: "019f7000-0000-7000-8000-000000000101"
    ),
    "native.moderation.report-integrity.penalties.revoke": Endpoint.revokeReportIntegrityPenalty(
        id: "019f7000-0000-7000-8000-000000000101"
    )
]

let reportPenaltyPageCursor = [
    "eyJpZCI6IjAxOWY3MDAwLTAwMDAtNzAwMC04MDAwLTAwMDAwMDAwMDEwMiIsInNjb3BlIjoie1wicmVzb3VyY2VcIjpcIn",
    "JlcG9ydC1hYnVzZS1wZW5hbHRpZXNcIixcInN0YXR1c1wiOlwiYWN0aXZlXCIsXCJ1c2VyX2lkXCI6bnVsbCxcInNvdXJj",
    "ZV9mbGFnX2lkXCI6bnVsbCxcIm9yZGVyXCI6XCJpZC1kZXNjXCJ9In0"
].joined()
