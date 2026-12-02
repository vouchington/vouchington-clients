import Foundation
import VouchaAPI

extension NativeRouteSurfaceViewModel {
    func bookmarkCollection(for userId: String) -> NativeBookmarkCollection? {
        guard let path = routeMatch?.path else { return nil }
        let parts = path.split(separator: "/").map(String.init)
        guard parts.count == 2 || parts.count == 3, parts[0] == "my" else { return nil }
        let segment = parts[1]
        let listType = parts.count == 2 ? "following" : parts[2]
        guard parts.count == 3 || ["news-sources", "podcasts", "channels"].contains(segment) else { return nil }

        if let route = dismissedFriendRecommendationsRoute(
            userId: userId,
            segment: segment,
            listType: listType
        ) {
            return .init(
                route: route,
                kind: .users,
                icon: "person",
                entityType: "user",
                inverseAction: inverseAction(entityType: "user", listType: listType)
            )
        }

        let collection = bookmarkCollectionRoute(userId: userId, segment: segment, listType: listType)
        guard let collection else { return nil }
        return .init(
            route: collection.route,
            kind: collection.kind,
            icon: bookmarkCollectionIcon(segment: segment),
            entityType: bookmarkEntityType(segment: segment),
            inverseAction: inverseAction(
                entityType: bookmarkMutationEntityType(segment: segment),
                listType: listType
            )
        )
    }

    private func bookmarkCollectionRoute(
        userId: String,
        segment: String,
        listType: String
    ) -> (route: NativeBookmarkRoute, kind: NativeBookmarkCollectionKind)? {
        switch segment {
        case "posts":
            (.posts(userId: userId, listType: listType), .posts)
        case "topics":
            (bookmarkRoute(userId: userId, entity: .topics, listType: listType, segment: segment), .generic)
        case "users":
            (bookmarkRoute(userId: userId, entity: .users, listType: listType, segment: segment), .generic)
        case "rss-feed-items", "news-items", "podcast-episodes", "videos":
            (
                bookmarkRoute(userId: userId, entity: .rssFeedItems, listType: listType, segment: segment),
                .rssFeedItems
            )
        case "urls":
            (bookmarkRoute(userId: userId, entity: .urls, listType: listType, segment: segment), .generic)
        case "domains":
            (bookmarkRoute(userId: userId, entity: .domains, listType: listType, segment: segment), .generic)
        case "communities":
            (bookmarkRoute(userId: userId, entity: .communities, listType: listType, segment: segment), .generic)
        case "news-sources", "podcasts", "channels":
            (bookmarkRoute(userId: userId, entity: .rssFeeds, listType: listType, segment: segment), .rssFeeds)
        default:
            nil
        }
    }

    private func bookmarkRoute(
        userId: String,
        entity: NativeBookmarkEntity,
        listType: String,
        segment: String
    ) -> NativeBookmarkRoute {
        let filter: NativeBookmarkFilter? = switch segment {
        case "rss-feed-items", "news-items": .media(.article)
        case "podcast-episodes": .media(.audio)
        case "videos": .media(.video)
        case "news-sources": .feed(.article)
        case "podcasts": .feed(.podcast)
        case "channels": .feed(.video)
        default: nil
        }
        return .collection(userId: userId, entity: entity, listType: listType, filter: filter)
    }

    private func bookmarkCollectionIcon(segment: String) -> String {
        switch segment {
        case "topics": "tag"
        case "users", "friend-recommendations": "person"
        case "urls": "link"
        case "domains": "globe"
        case "communities": "person.3"
        case "news-items", "podcast-episodes", "videos", "rss-feed-items": "newspaper"
        case "news-sources", "podcasts", "channels": "list.bullet.rectangle"
        default: "doc.text"
        }
    }

    private func bookmarkEntityType(segment: String) -> String {
        switch segment {
        case "posts": "post"
        case "topics": "topic"
        case "users", "friend-recommendations": "user"
        case "rss-feed-items", "news-items", "podcast-episodes", "videos": "rss_feed_item"
        case "news-sources", "podcasts", "channels": "rss_feed"
        case "urls": "url"
        case "domains": "hostname"
        case "communities": "community"
        default: segment
        }
    }

    private func bookmarkMutationEntityType(segment: String) -> String {
        segment == "domains" ? "url_hostname" : bookmarkEntityType(segment: segment)
    }

    private func dismissedFriendRecommendationsRoute(
        userId: String,
        segment: String,
        listType: String
    ) -> NativeBookmarkRoute? {
        guard segment == "friend-recommendations", listType == "dismissed" else { return nil }
        return .dismissedFriends(userId: userId)
    }
}

struct NativeBookmarkCollection {
    let route: NativeBookmarkRoute
    let kind: NativeBookmarkCollectionKind
    let icon: String
    let entityType: String
    let inverseAction: NativeBookmarkRow.InverseAction?
}

enum NativeBookmarkCollectionKind: Equatable {
    case generic
    case posts
    case rssFeedItems
    case rssFeeds
    case users
}
