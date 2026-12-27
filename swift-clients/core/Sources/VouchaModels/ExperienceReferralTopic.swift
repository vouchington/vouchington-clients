public struct ExperienceReferralTopic: Codable, Sendable {
    public let id: String
    public let slug: String
    public let topicType: String
    @RequiredNullable
    public var referralProgramId: String?
    @RequiredNullable
    public var referralProgramSlug: String?
}

public extension Post {
    /// Server order determines which program the Experience promotes.
    var experienceReferralProgramId: String? {
        guard postType == .experience, deletedAt == nil, placeholderState == nil else { return nil }
        for topic in experienceReferralTopics ?? [] {
            let program = topic.topicType == "referral_program" ? topic.id : topic.referralProgramId
            if let program, !program.isEmpty { return program }
        }
        return nil
    }
}
