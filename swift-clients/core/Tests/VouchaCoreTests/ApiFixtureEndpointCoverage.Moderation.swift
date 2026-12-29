@testable import VouchaAPI
import VouchaModels

let reviewQueueInReviewPostId = "019e8300-5e60-7000-8000-000000000000"
let reviewQueueRejectedPostId = "019e82f2-a2c0-7000-8000-000000000000"
let reviewQueuePageOneEndCursor = "eyJpZCI6IjAxOWU4MmYyLWEyYzAtNzAwMC04MDAwLTAwMDAwMDAwMDAwMCJ9"
let moderationFlatReportId = "019f6559-6b31-7171-b5b1-ccd9d702c45e"
let moderationClusteredPageOneEndCursor =
    "eyJjbHVzdGVyIjp0cnVlLCJjcmVhdGVkX2F0IjoiMjAyNi0wNi0wMVQxMjowNTowMC4wMDAwMDBaIiwiZW50aXR5X3R5cGUiOiJwb3N0IiwiaWQiOiIwMDAwMDAwMC0wMDAwLTcwMDAtODAwMC0wMDAwMDAwMDAxMDMiLCJzb3J0IjoiY3JlYXRlZF9hdF9kZXNjIiwic3RhdHVzIjoicGVuZGluZyIsInNjb3BlIjoie1wiYXVkaWVuY2VcIjpcInN0YWZmXCIsXCJvd25lcklkXCI6bnVsbH0ifQ"

extension ApiFixtureEndpointCoverageTests {
    static let moderationEndpointRegistry: [String: Endpoint] = [
        "native.calibration.report": Endpoint.calibration(.topic, .report),
        "native.calibration.sample": Endpoint.calibration(.topic, .sample),
        "native.calibration.label": Endpoint.calibration(.topic, .label("00000000-0000-7000-8000-000000000941", .same)),
        "native.calibration.apply": Endpoint.calibration(.topic, .apply(0.1251)),
        "engineering.admin.classifiers.list": Endpoint.staffClassifiers(),
        "native.moderation.topic-claims.pending": Endpoint.pendingTopicClaims(),
        "native.moderation.topic-claims.verification": Endpoint
            .verifyTopicClaim(id: "00000000-0000-7000-8000-000000000401"),
        "native.moderation.topic-claims.rejection": Endpoint.rejectTopicClaim(
            id: "00000000-0000-7000-8000-000000000401", reason: "Insufficient evidence"
        ),
        "native.moderation.topic-claims.revocation": Endpoint.revokeTopicClaim(
            id: "00000000-0000-7000-8000-000000000401", reason: "Evidence withdrawn"
        ),
        "native.moderation.mod-notes.default": Endpoint
            .userModerationNotes(userId: "00000000-0000-7000-8000-000000000911"),
        "native.moderation.mod-notes.create.default": Endpoint.createUserModerationNote(
            userId: "00000000-0000-7000-8000-000000000911", body: "Observed repeated spam.",
            communityId: "00000000-0000-7000-8000-000000000914"
        ),
        "native.moderation.reports.default": Endpoint.moderationReports(status: .pending, limit: 25),
        "native.moderation.reports.clustered.default": Endpoint.clusteredModerationReports(
            status: .pending,
            limit: 4
        ),
        "native.moderation.reports.member.default": Endpoint.moderationReports(status: .pending, limit: 25),
        "native.moderation.reports.clustered.page-2": Endpoint.clusteredModerationReports(
            status: .pending,
            after: moderationClusteredPageOneEndCursor,
            limit: 3
        ),
        "native.moderation.report-judgement.default": Endpoint.rerunModerationReportJudgement(
            reportId: moderationFlatReportId
        ),
        "native.moderation.report-judgement-run.pending": Endpoint.moderationReportJudgementRun(
            reportId: moderationFlatReportId,
            runId: "00000000-0000-7000-8000-000000000303"
        ),
        "native.moderation.report-judgement-run.succeeded": Endpoint.moderationReportJudgementRun(
            reportId: moderationFlatReportId,
            runId: "00000000-0000-7000-8000-000000000303"
        ),
        "native.moderation.report-judgement-run.failed": Endpoint.moderationReportJudgementRun(
            reportId: moderationFlatReportId,
            runId: "00000000-0000-7000-8000-000000000303"
        ),
        "native.moderation.report-judgement-run.expired": Endpoint.moderationReportJudgementRun(
            reportId: moderationFlatReportId,
            runId: "00000000-0000-7000-8000-000000000303"
        ),
        "native.moderation.report-detail.pending": Endpoint.moderationReport(reportId: moderationFlatReportId),
        "native.moderation.report-detail.saved": Endpoint.moderationReport(reportId: moderationFlatReportId),
        "native.moderation.delete-post.deleted": Endpoint.deletePost(
            postId: "019e8300-5e60-7000-8000-000000000000", expectedRemoved: true
        ),
        "native.moderation.delete-post.removed-from-community": Endpoint.deletePost(
            postId: "019e8300-5e60-7000-8000-000000000000", expectedRemoved: false
        ),
        "native.moderation.report-resolution.reviewed": Endpoint.resolveModerationReport(
            reportId: moderationFlatReportId,
            status: .reviewed
        ),
        "native.moderation.admin-warning.report": adminWarningFixtureEndpoint(),
        "native.moderation.ban-evasion.confirm": confirmBanEvasionFixtureEndpoint(),
        "native.moderation.ban-evasion.dismiss": dismissBanEvasionFixtureEndpoint(),
        "native.moderation.appeals.default": Endpoint.appeals(status: .pending, limit: 25),
        "native.moderation.disputes.default": Endpoint.disputes(status: .pending, limit: 25),
        "native.moderation.review-queue.default": Endpoint.adminReviewQueue(limit: 2),
        "native.moderation.review-queue.page-2": Endpoint.adminReviewQueue(
            after: reviewQueuePageOneEndCursor,
            limit: 2
        ),
        "native.moderation.clearance.approved": Endpoint.updatePostClearance(
            postId: reviewQueueInReviewPostId,
            status: .approved
        ),
        "native.moderation.clearance.rejected": Endpoint.updatePostClearance(
            postId: reviewQueueInReviewPostId,
            status: .rejected
        ),
        "native.moderation.clearance.in-review": Endpoint.updatePostClearance(
            postId: reviewQueueRejectedPostId,
            status: .inReview
        ),
        "native.moderation.modlog.default": Endpoint.adminModlog(),
        "native.moderation.analytics.default": Endpoint.adminModerationAnalytics(range: "30d"),
        "native.moderation.transparency.default": Endpoint.moderationTransparency(range: "30d"),
        "native.community.moderation-transparency.default": Endpoint.communityModerationTransparency(
            idOrSlug: "fixture-community",
            range: "30d"
        ),
        "native.moderation.report-integrity.default": Endpoint.reportIntegrityFlags()
    ]

    private static func adminWarningFixtureEndpoint() -> Endpoint {
        try! Endpoint.issueAdminWarning(
            target: .report(moderationFlatReportId),
            reason: "Repeated harassment",
            publicMessage: "Stop contacting this user.",
            resolveReport: true
        )
    }

    private static func confirmBanEvasionFixtureEndpoint() -> Endpoint {
        Endpoint.confirmCommunityBanEvasion(communityIdOrSlug: "community-1", userId: "user-2")
    }

    private static func dismissBanEvasionFixtureEndpoint() -> Endpoint {
        Endpoint.dismissCommunityBanEvasion(communityIdOrSlug: "community-1", userId: "user-2")
    }
}
