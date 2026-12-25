import Foundation

public extension Endpoint {
    /// The member's own experiences, newest first: what a review can link to.
    static func authorExperiences(creatorId: String, after: String? = nil) -> Endpoint {
        var items: [URLQueryItem] = [
            .init(name: "creator", value: creatorId),
            .init(name: "post_types", value: "experience"),
            .init(name: "sort", value: "new"),
            .init(name: "time_range", value: "all")
        ]
        if let after {
            items.append(.init(name: "after", value: after))
        }
        return Endpoint(.GET, path: "/api/v1/posts", queryItems: items)
    }
}
