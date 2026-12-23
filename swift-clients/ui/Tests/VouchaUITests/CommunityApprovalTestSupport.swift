import Foundation

enum CommunityApprovalTestSupport {
    struct Pending {
        let id: String
        var version: String?
        var link: String?
    }

    static func version(_ postId: String) -> String {
        "version-\(postId)"
    }

    static func pendingPage(_ posts: [Pending], nextCursor: String? = nil) -> Data {
        let page: [String: Any] = [
            "results": posts.map { ["__entity_type": "post", "id": $0.id] },
            "posts": Dictionary(uniqueKeysWithValues: posts.map { post in
                (post.id, ["id": post.id, "review_version": post.version ?? version(post.id)])
            }),
            "post_link_embeds": Dictionary(uniqueKeysWithValues: posts.compactMap { post in
                post.link.map { (post.id, ["source_url": $0]) }
            }),
            "page_info": [
                "end_cursor": nextCursor as Any? ?? NSNull(),
                "has_next_page": nextCursor != nil,
                "start_cursor": NSNull()
            ]
        ]
        return (try? JSONSerialization.data(withJSONObject: page)) ?? Data()
    }
}
