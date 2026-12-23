@testable import VouchaFeatures
import VouchaModels

/// The member belongs to two households of one owner and one household of another.
@MainActor
struct FinancialAccessContext {
    let service: HouseholdServiceStub
    let viewModel: HouseholdViewModel

    func change(_ granted: Bool) async {
        await viewModel.setFinancialAccess(granted, membershipId: "member-first", householdId: "first")
    }

    func granted(_ householdId: String) -> Bool? {
        viewModel.sections.first { $0.id == householdId }?.members.first?.financialAccessGranted
    }

    func setServerState(_ granted: Bool?) {
        for id in ["first", "second"] {
            service.membershipPages[id] = makeAccessPage(householdId: id, granted: granted)
        }
    }
}

@MainActor
func makeFinancialAccessContext(granted: Bool?) async -> FinancialAccessContext {
    let service = HouseholdServiceStub()
    service.memberHouseholdPages[nil] = HouseholdPage(results: [
        makeHousehold(id: "first", ownerId: "owner"),
        makeHousehold(id: "second", ownerId: "owner"),
        makeHousehold(id: "unrelated", ownerId: "someone-else")
    ])
    let context = FinancialAccessContext(service: service, viewModel: makeHouseholdViewModel(service: service))
    context.setServerState(granted)
    service.membershipPages["unrelated"] = makeAccessPage(householdId: "unrelated", granted: granted)
    await context.viewModel.load()
    return context
}

/// The server sends `nil` for other members, so only the viewer's row carries a state.
func makeAccessPage(householdId: String, granted: Bool?) -> HouseholdMembershipPage {
    HouseholdMembershipPage(results: [
        makeHouseholdMembership(
            id: "member-\(householdId)",
            householdId: householdId,
            financialAccessGranted: granted
        )
    ])
}

@MainActor
func makeAccessSection(
    id: String,
    ownerId: String,
    granted: Bool?,
    isOwned: Bool
) -> HouseholdMembershipSection {
    HouseholdMembershipSection(
        household: makeHousehold(id: id, ownerId: ownerId),
        members: makeAccessPage(householdId: id, granted: granted).results,
        isLoading: false,
        errorMessage: nil,
        isOwned: isOwned
    )
}
