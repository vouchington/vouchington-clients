public struct StaffClassifier: Codable, Identifiable, Sendable {
    public struct Prompt: Codable, Sendable {
        public let id: String
        public let modelName: String
        public let modelProvider: String
        public let defaultLowerThreshold: Double
        public let defaultUpperThreshold: Double
        public let activatedAt: String?
    }

    public let id: String
    public let slug: String
    public let primitive: String
    public let candidateKind: String
    public let activatedAt: String?
    public let deactivatedAt: String?
    public let activePromptVersion: Prompt?

    public func encode(to encoder: any Encoder) throws {
        var values = encoder.container(keyedBy: CodingKeys.self)
        try values.encode(id, forKey: .id)
        try values.encode(slug, forKey: .slug)
        try values.encode(primitive, forKey: .primitive)
        try values.encode(candidateKind, forKey: .candidateKind)
        try values.encode(activatedAt, forKey: .activatedAt)
        try values.encode(deactivatedAt, forKey: .deactivatedAt)
        try values.encode(activePromptVersion, forKey: .activePromptVersion)
    }
}
