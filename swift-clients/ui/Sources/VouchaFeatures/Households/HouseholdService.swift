import VouchaAPI
import VouchaModels

@MainActor
protocol HouseholdServicing {
    func households(access: HouseholdAccess, after: String?, limit: Int) async throws -> HouseholdPage
    func createHousehold() async throws -> Household
    func memberships(householdId: String, after: String?, limit: Int) async throws -> HouseholdMembershipPage
    func removeMembership(householdId: String, membershipId: String) async throws
    func setFinancialAccess(householdId: String, granted: Bool) async throws
}

@MainActor
final class HouseholdService: HouseholdServicing {
    private let client: APIClient

    init(client: APIClient) {
        self.client = client
    }

    func households(access: HouseholdAccess, after: String?, limit: Int) async throws -> HouseholdPage {
        try await client.send(.households(access: access, after: after, limit: limit))
    }

    func currentIndividual() async throws -> HouseholdIndividual {
        let response: CurrentIndividualResponse = try await client.send(.currentIndividual)
        return response.individual
    }

    func createHousehold() async throws -> Household {
        let response: HouseholdCreateResponse = try await client.send(.createHousehold)
        return response.household
    }

    func memberships(householdId: String, after: String?, limit: Int) async throws -> HouseholdMembershipPage {
        try await client.send(.householdMemberships(householdId: householdId, after: after, limit: limit))
    }

    func removeMembership(householdId: String, membershipId: String) async throws {
        let _: HouseholdEmptyResponse = try await client.send(
            .deleteHouseholdMembership(householdId: householdId, membershipId: membershipId)
        )
    }

    func setFinancialAccess(householdId: String, granted: Bool) async throws {
        // Read before the first suspension, so the write is never sent with another account's session.
        let epoch = client.sessionEpoch
        let _: HouseholdEmptyResponse = try await client.send(
            .householdFinancialAccess(householdId: householdId, granted: granted),
            expectedSessionEpoch: epoch
        )
    }
}

private struct HouseholdEmptyResponse: Decodable {}
