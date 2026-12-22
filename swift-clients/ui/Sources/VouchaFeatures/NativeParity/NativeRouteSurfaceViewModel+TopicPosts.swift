import Foundation
import VouchaAPI

extension NativeRouteSurfaceViewModel {
    /// Only existing topic post-collection subroutes use the post list. The topic root remains detail.
    var topicPostCollection: String? {
        guard destination == .topicDetail || destination == .sourceDetail,
              let path = routeMatch?.path,
              path.split(separator: "/").count == 3,
              let collection = path.split(separator: "/").last.map(String.init),
              ["posts", "discussions", "reviews", "experiences"].contains(collection)
        else { return nil }
        return collection
    }

    var topicPostSort: String {
        guard let collection = topicPostCollection else { return "hot" }
        return collection == "experiences" || !isSignedIn ? "new" : "following_new"
    }

    var topicPostType: String? {
        switch topicPostCollection {
        case "reviews": "review"
        case "experiences": "experience"
        default: nil
        }
    }

    func topicPostFilter(client: APIClient) async throws -> NativePostTopicFilter? {
        guard let collection = topicPostCollection else { return nil }
        if topicDetailId == nil {
            let response: NativeTopicDetailResponse = try await client.send(.topic(id: routeEntityId))
            topicDetailId = response.topic.id
        }
        guard let topicDetailId else { return nil }
        return switch collection {
        case "reviews": .reviewTopic(topicDetailId)
        case "experiences": .experienceTopic(topicDetailId)
        default: .topics(topicDetailId)
        }
    }
}
