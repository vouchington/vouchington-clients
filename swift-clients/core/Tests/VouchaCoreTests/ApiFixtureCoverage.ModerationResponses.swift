import VouchaModels
import VouchaTestSupport

typealias MemberAppealReadResponse = MemberAppealFixture<ModerationAppealReadProjection>

struct ModerationAppealSubmissionResponse: Codable {
    let appeal: ModerationAppeal
    let isDuplicate: Bool
}

struct ModerationDisputeReadResponse: Codable {
    let dispute: ModerationDisputeReadProjection
}
