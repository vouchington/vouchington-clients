public struct MemberAppealFixture<Appeal: Codable & Sendable>: Codable, Sendable {
    public let appeal: Appeal
}
