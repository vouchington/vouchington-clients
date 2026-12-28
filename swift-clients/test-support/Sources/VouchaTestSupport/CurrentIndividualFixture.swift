public struct CurrentIndividualFixture<Individual: Codable & Sendable>: Codable, Sendable {
    public let individual: Individual
}
