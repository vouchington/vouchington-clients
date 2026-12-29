public struct PostDeletionResponse: Codable, Sendable {
    public enum Outcome: String, Codable, Sendable {
        case deleted
        case removedFromCommunity = "removed_from_community"
    }

    public let outcome: Outcome
}
