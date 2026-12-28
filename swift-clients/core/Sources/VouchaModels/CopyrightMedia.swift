public struct PostImagePlacement: Codable, Identifiable, Sendable {
    public let imageId: String
    public let placementId: String
    public let placementRevision: Int
    public let orderIndex: Int
    public let caption: String

    public var id: String {
        placementId
    }
}
