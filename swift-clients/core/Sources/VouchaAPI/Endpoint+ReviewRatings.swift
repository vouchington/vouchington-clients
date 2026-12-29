import VouchaModels

private struct RatingReplacement: Encodable {
    struct Value: Encodable {
        let topicId: String
        let rating: Int
        let orderIndex: Int
    }

    let expectedRatings: [Value]
    let ratings: [Value]
}

public extension Endpoint {
    static func replaceReviewRatings(postId: String, original: [ReviewRating], edits: [String: Int]) -> Endpoint {
        let expected = original.map {
            RatingReplacement.Value(topicId: $0.topicId, rating: $0.rating, orderIndex: $0.orderIndex)
        }
        let updated = expected.map {
            RatingReplacement.Value(
                topicId: $0.topicId,
                rating: edits[$0.topicId] ?? $0.rating,
                orderIndex: $0.orderIndex
            )
        }
        return Endpoint(
            .PUT,
            path: "/api/v1/posts/\(pathSegment(postId))/ratings",
            body: RatingReplacement(expectedRatings: expected, ratings: updated)
        )
    }
}
