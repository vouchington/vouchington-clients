import Foundation

/// One experience in a series. The server sends no author here, so none is shown.
public struct ExperienceSeriesMember: Codable, Sendable, Identifiable, Equatable {
    public let id: String
    public let title: String
    public let slug: String?
    public let declaredLanguage: String?
    public let linguaRsDetectedLanguage: String?

    /// By ID, not slug: the post screen reads the root post's vote and embed under the ID it was opened with.
    public var path: String {
        "/experience/\(id)"
    }
}

public struct ExperienceSeriesNeighbors: Codable, Sendable, Equatable {
    public let previous: [ExperienceSeriesMember]
    public let next: [ExperienceSeriesMember]
}

/// Whose experience a post reports. The author and administrators can see it.
public struct ExperienceSubject: Codable, Sendable, Equatable {
    public let individualId: String
}

/// A series the signed-in member follows or subscribes to. `id` names the relationship, not a post.
public struct ExperienceSeriesRelationship: Decodable, Sendable, Identifiable, Equatable {
    public let id: String
    /// Null when the member can no longer read any experience in the series.
    public let title: String?
    public let declaredLanguage: String?
    public let linguaRsDetectedLanguage: String?
    public var followedAt: Date?
    public var subscribedAt: Date?

    public var isActive: Bool {
        followedAt != nil || subscribedAt != nil
    }
}

/// What a follow-up takes from the experience it continues. The server refuses another subject or anonymity.
public struct ExperienceFollowUp: Sendable, Equatable {
    public let postId: String
    /// Nil continues a free-form experience.
    public let templateKey: ExperienceTemplateKey?
    public let subjectIndividualId: String
    public let isAnonymous: Bool

    /// Nil unless the server allows a follow-up and the composer can create this series' template.
    public init?(envelope: PostEnvelope) {
        guard envelope.post.offersExperienceFollowUp,
              let subject = envelope.experienceSubject
        else { return nil }
        postId = envelope.post.id
        templateKey = envelope.post.experienceTemplateKey.flatMap(ExperienceTemplateKey.init(rawValue:))
        subjectIndividualId = subject.individualId
        isAnonymous = envelope.post.isAnonymous
    }
}

public extension Post {
    /// Keeps what a rebuilt or edited copy does not carry, such as the series controls the edit response omits.
    mutating func inheritExperience(from post: Post) {
        experienceReferralTopics = experienceReferralTopics ?? post.experienceReferralTopics
        experienceTemplateKey = experienceTemplateKey ?? post.experienceTemplateKey
        structuredData = structuredData ?? post.structuredData
        experienceSeriesPreview = experienceSeriesPreview ?? post.experienceSeriesPreview
        experienceSeriesNeighbors = experienceSeriesNeighbors ?? post.experienceSeriesNeighbors
        canAddExperienceFollowUp = canAddExperienceFollowUp ?? post.canAddExperienceFollowUp
        canFollowExperienceSeries = canFollowExperienceSeries ?? post.canFollowExperienceSeries
    }

    var offersExperienceFollowUp: Bool {
        canAddExperienceFollowUp == true
            && (experienceTemplateKey.map { ExperienceTemplateKey(rawValue: $0) != nil } ?? true)
    }

    /// The latest experiences to list on a card. A list of only this post says nothing.
    var experienceSeriesLatest: [ExperienceSeriesMember] {
        let members = experienceSeriesPreview ?? []
        return members.contains { $0.id != id } ? members : []
    }
}
