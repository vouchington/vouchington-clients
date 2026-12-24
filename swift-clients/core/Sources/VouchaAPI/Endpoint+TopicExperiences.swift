import Foundation

public extension Endpoint {
    static func topicExperienceSummary(idOrSlug: String) -> Endpoint {
        Endpoint(.GET, path: "/api/v1/topics/\(pathSegment(idOrSlug))/experience-summary")
    }
}
