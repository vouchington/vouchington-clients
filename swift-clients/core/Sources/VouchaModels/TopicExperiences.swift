import Foundation

/// `experience_summary` of `GET /api/v1/topics/:idOrSlug/experience-summary`.
public struct TopicExperienceSummary: Decodable, Sendable {
    public struct Count: Sendable {
        /// Nil counts the free-form reports.
        public let outcome: String?
        public let count: Int
    }

    let outcomeCounts: [String: Int]
    let freeFormCount: Int

    /// Largest first, then by outcome with free-form ahead of a tie, as on the web.
    public var orderedCounts: [Count] {
        var counts = outcomeCounts.map { Count(outcome: $0.key, count: $0.value) }
        if freeFormCount > 0 { counts.append(Count(outcome: nil, count: freeFormCount)) }
        return counts.sorted {
            $0.count != $1.count ? $0.count > $1.count : ($0.outcome ?? "") < ($1.outcome ?? "")
        }
    }
}

public struct TopicExperienceSummaryResponse: Decodable, Sendable {
    public let experienceSummary: TopicExperienceSummary
}

/// What the topic's Experience list shows of one report. It names no author, as on the web.
public struct TopicExperienceRow: Identifiable, Sendable {
    public let id: String
    public let slug: String?
    public let title: String?
    public let declaredLanguage: String?
    public let detectedLanguage: String?
    public let outcome: String?
    public let outcomeText: String?
    public let occurredOn: String?
    public let monthOnly: Bool
}

/// The page of `GET /api/v1/posts?experience_topic=` with the facts the server adds for that filter.
public struct TopicExperiencePage: Decodable, Sendable {
    struct Result: Decodable {
        let id: String
        let entityId: String?
    }

    struct Report: Decodable {
        let id: String
        let slug: String?
        let postType: PostType
        let title: String?
        let declaredLanguage: String?
        let linguaRsDetectedLanguage: String?
    }

    struct Facts: Decodable {
        let outcome: String?
        let outcomeText: String?
        let occurredOn: String?
        let occurredPrecision: String?
    }

    let results: [Result]
    public let pageInfo: Page<String>.PageInfo
    let posts: [String: Report]
    let postExperienceFacts: [String: Facts]?
    let bookmarks: [String: [String: Bool]]?

    /// Experiences in server order, without the ones the viewer hid.
    public var rows: [TopicExperienceRow] {
        results.compactMap { result in
            guard let post = posts[result.entityId ?? result.id], post.postType == .experience,
                  bookmarks?[post.id]?["hide"] != true else { return nil }
            let facts = postExperienceFacts?[post.id]
            return TopicExperienceRow(
                id: post.id, slug: post.slug, title: post.title,
                declaredLanguage: post.declaredLanguage, detectedLanguage: post.linguaRsDetectedLanguage,
                outcome: facts?.outcome, outcomeText: facts?.outcomeText,
                occurredOn: facts?.occurredOn, monthOnly: facts?.occurredPrecision == "month"
            )
        }
    }
}
