import Foundation

public struct ReviewRating: Codable, Sendable, Hashable {
    public struct RatedTopic: Codable, Sendable, Hashable {
        public let name: String
    }

    public let topicId: String
    public var rating: Int
    public let updatedAt: Date?
    public let orderIndex: Int
    public let topic: RatedTopic
}
