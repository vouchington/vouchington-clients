import Foundation

public struct NativePostComposeReviewTopicRatingDraft: Identifiable, Sendable {
    public let id = UUID()
    public var topicId = ""
    public var rating = 0

    public init(topicId: String = "", rating: Int = 0) {
        self.topicId = topicId
        self.rating = rating
    }
}

extension NativePostComposeReviewTopicRatingDraft {
    var hasContent: Bool {
        !topicId.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || rating > 0
    }

    var isValid: Bool {
        !topicId.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && rating > 0
    }
}
