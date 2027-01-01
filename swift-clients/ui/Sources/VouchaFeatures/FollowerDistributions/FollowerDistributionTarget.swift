import VouchaAPI
import VouchaModels

public enum FollowerDistributionTarget: Sendable, Equatable {
    case post(String)
    case rssFeedItem(String)

    func shareEndpoint(note: String?) -> Endpoint {
        switch self {
        case let .post(id): .sharePostWithFollowers(postId: id, note: note)
        case let .rssFeedItem(id): .shareRssFeedItemWithFollowers(rssFeedItemId: id, note: note)
        }
    }

    func sendEndpoint(request: FollowerDistributionRequest) -> Endpoint {
        switch self {
        case let .post(id): .sendPostToFollowers(postId: id, request: request)
        case let .rssFeedItem(id): .sendRssFeedItemToFollowers(rssFeedItemId: id, request: request)
        }
    }
}

public func canDistributeToFollowers(_ post: Post, currentUserId: String?, isSignedIn: Bool) -> Bool {
    isSignedIn && currentUserId != nil && post.createdById != currentUserId && post.postType != .comment &&
        post.parentId == nil && post.privacy == .public && (post.broadcast == .everyone || post.broadcast == .users)
}
