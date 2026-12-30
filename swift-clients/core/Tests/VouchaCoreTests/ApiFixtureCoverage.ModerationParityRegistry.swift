import Foundation
import VouchaModels

/// Calibration returns camel-case metrics alongside two database columns on each pair.
private enum PairColumn: String, CodingKey {
    case left = "left_text"
    case right = "right_text"
}

private func checkCalibration(_ id: String) throws {
    try assertFixtureCoversDTO(id, as: CalibrationReport.self, keyEncodingStrategy: .custom { path in
        let key = path[path.count - 1]
        switch key.stringValue {
        case "leftText": return PairColumn.left
        case "rightText": return PairColumn.right
        default: return key
        }
    })
}

let moderationParityFixtureCoverage: [RegisteredFixture] = [
    RegisteredFixture(id: "native.calibration.report") {
        try checkCalibration($0)
    },
    RegisteredFixture(id: "native.calibration.sample") {
        try checkCalibration($0)
    },
    RegisteredFixture(id: "native.calibration.label") {
        try checkCalibration($0)
    },
    RegisteredFixture(id: "native.calibration.apply") {
        try checkCalibration($0)
    },
    RegisteredFixture(id: "engineering.admin.classifiers.list") {
        try assertFixtureCoversDTO($0, as: Page<StaffClassifier>.self)
    },
    RegisteredFixture(id: "native.moderation.delete-post.deleted") {
        try assertFixtureCoversDTO($0, as: PostDeletionResponse.self)
    },
    RegisteredFixture(id: "native.moderation.delete-post.removed-from-community") {
        try assertFixtureCoversDTO($0, as: PostDeletionResponse.self)
    },
    RegisteredFixture(id: "native.moderation.context.member") {
        try assertFixtureCoversDTO($0, as: UserModerationContextResponse.self)
    },
    RegisteredFixture(id: "native.moderation.context.staff") {
        try assertFixtureCoversDTO($0, as: UserModerationContextResponse.self)
    },
    RegisteredFixture(id: "native.moderation.topic-claims.pending") {
        try assertFixtureCoversDTO($0, as: PendingTopicClaimsResponse.self)
    },
    RegisteredFixture(id: "native.moderation.topic-claims.verification") {
        try assertFixtureCoversDTO($0, as: TopicClaimResponse.self)
    },
    RegisteredFixture(id: "native.moderation.topic-claims.rejection") {
        try assertFixtureCoversDTO($0, as: TopicClaimResponse.self)
    },
    RegisteredFixture(id: "native.moderation.topic-claims.revocation") {
        try assertFixtureCoversDTO($0, as: TopicClaimResponse.self)
    },
    RegisteredFixture(id: "native.moderation.mod-notes.default") {
        try assertFixtureCoversDTO($0, as: UserModerationNotesResponse.self)
    },
    RegisteredFixture(id: "native.moderation.mod-notes.create.default") {
        try assertFixtureCoversDTO($0, as: UserModerationNoteResponse.self)
    },
    RegisteredFixture(id: "native.moderation.removed-posts.default") {
        try assertFixtureCoversDTO($0, as: MemberRemovedPostNoticesResponse.self)
    },
    RegisteredFixture(id: "native.moderation.removed-posts.page-2") {
        try assertFixtureCoversDTO($0, as: MemberRemovedPostNoticesResponse.self)
    },
    RegisteredFixture(id: "native.moderation.disputes.detail.member.default") {
        try assertFixtureCoversDTO($0, as: ModerationDisputeReadResponse.self)
    },
    RegisteredFixture(id: "native.moderation.disputes.detail.default") {
        try assertFixtureCoversDTO(
            $0,
            as: ReviewDisputeResponse.self,
            ignoring: reviewDisputeEnvelopeNilFieldIgnores
        )
    },
    RegisteredFixture(id: "native.moderation.disputes.update.default") {
        try assertFixtureCoversDTO(
            $0,
            as: ReviewDisputeResponse.self,
            ignoring: reviewDisputeEnvelopeNilFieldIgnores
        )
    },
    RegisteredFixture(id: "native.moderation.disputes.approval.default") {
        try assertFixtureCoversDTO(
            $0,
            as: ReviewDisputeResponse.self,
            ignoring: reviewDisputeEnvelopeNilFieldIgnores
        )
    },
    RegisteredFixture(id: "native.moderation.disputes.delivery.default") {
        try assertFixtureCoversDTO(
            $0,
            as: ReviewDisputeResponse.self,
            ignoring: reviewDisputeEnvelopeNilFieldIgnores
        )
    },
    RegisteredFixture(id: "native.moderation.disputes.resolution.remove") {
        try assertFixtureCoversDTO(
            $0,
            as: ReviewDisputeResponse.self,
            ignoring: reviewDisputeEnvelopeNilFieldIgnores
        )
    },
    RegisteredFixture(id: "native.moderation.disputes.resolution.annotate") {
        try assertFixtureCoversDTO(
            $0,
            as: ReviewDisputeResponse.self,
            ignoring: reviewDisputeEnvelopeNilFieldIgnores
        )
    },
    RegisteredFixture(id: "native.moderation.disputes.resolution.dismiss") {
        try assertFixtureCoversDTO(
            $0,
            as: ReviewDisputeResponse.self,
            ignoring: reviewDisputeEnvelopeNilFieldIgnores
        )
    },
    RegisteredFixture(id: "native.moderation.disputes.resolution-drafts.default") {
        try assertFixtureCoversDTO($0, as: ReviewDisputeQueueResponse.self)
    },
    RegisteredFixture(id: "native.moderation.exposure.default") {
        try assertFixtureCoversDTO($0, as: ModerationExposureResponse.self)
    },
    RegisteredFixture(id: "native.moderation.reveals.default") {
        try assertFixtureCoversDTO($0, as: ModerationExposureResponse.self)
    }
]

private let reviewDisputeEnvelopeNilFieldIgnores: Set<String> = [
    "dispute.ai_drafted_at",
    "dispute.ai_internal_response",
    "dispute.ai_public_response",
    "dispute.approved_at",
    "dispute.approved_by_id",
    "dispute.drafted_at",
    "dispute.edited_at",
    "dispute.edited_by_id",
    "dispute.internal_notes",
    "dispute.latest_lifecycle_change_id",
    "dispute.model",
    "dispute.public_response",
    "dispute.resolution_action",
    "dispute.resolved_at",
    "dispute.resolved_by_id",
    "dispute.sent_at"
]
