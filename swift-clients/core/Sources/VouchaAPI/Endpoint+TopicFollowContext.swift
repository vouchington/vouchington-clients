import Foundation

public extension Endpoint {
    static func topicFollowContext(idOrSlug: String, after: String? = nil) -> Endpoint {
        Endpoint(
            .GET,
            path: "/api/v1/topics/\(pathSegment(idOrSlug))/follow-context",
            queryItems: after.map { [URLQueryItem(name: "after", value: $0)] } ?? []
        )
    }
}
