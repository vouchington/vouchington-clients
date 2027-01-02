import Foundation
import VouchaAPI

extension NativeRouteSurfaceViewModel {
    /// Only existing topic post-collection subroutes use the post list. The topic root remains detail.
    var topicPostCollection: String? {
        topicSubroute.flatMap { ["posts", "discussions", "reviews"].contains($0) ? $0 : nil }
    }

    /// The topic whose Experiences section this route is. That section has its own surface.
    var topicExperiencesTopic: String? {
        topicSubroute == "experiences" ? routeEntityId : nil
    }

    private var topicSubroute: String? {
        guard destination == .topicDetail || destination == .sourceDetail,
              let path = routeMatch?.path,
              path.split(separator: "/").count == 3
        else { return nil }
        return path.split(separator: "/").last.map(String.init)
    }

    var topicPostSort: String {
        guard topicPostCollection != nil else { return "hot" }
        return isSignedIn ? "following_new" : "new"
    }

    var topicPostType: String? {
        topicPostCollection == "reviews" ? "review" : nil
    }

    func topicPostFilter(client: APIClient) async throws -> NativePostTopicFilter? {
        guard let collection = topicPostCollection else { return nil }
        if topicDetailId == nil {
            let response: NativeTopicDetailResponse = try await client.send(.topic(id: routeEntityId))
            topicDetailId = response.topic.id
        }
        guard let topicDetailId else { return nil }
        recordEntityVisit(.topic, id: topicDetailId)
        return collection == "reviews" ? .reviewTopic(topicDetailId) : .topics(topicDetailId)
    }
}
