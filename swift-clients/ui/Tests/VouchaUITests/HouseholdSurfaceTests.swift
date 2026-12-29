import Observation
import ViewInspector
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaLocalization
@testable import VouchaModels
import XCTest

@MainActor
final class HouseholdSurfaceTests: XCTestCase {
    func testEmbeddedMembersRenderAndContinueFromTheirOwnCursor() async throws {
        let service = HouseholdServiceStub()
        let home = makeHousehold(id: "shared", ownerId: "other")
        let member = makeHouseholdMembership(id: "first", householdId: home.id)
        let preview = HouseholdMembershipPage(
            results: [member], pageInfo: .init(hasNextPage: true, endCursor: "members+/=")
        )
        service.memberHouseholdPages[nil] = HouseholdPage(
            results: [home], pageInfo: .init(hasNextPage: true, endCursor: "homes"),
            membershipPages: [home.id: preview]
        )
        service.memberHouseholdPages["homes"] = HouseholdPage(
            results: [home], pageInfo: .init(hasNextPage: false),
            membershipPages: [home.id: .init(results: [])]
        )
        let viewModel = makeHouseholdViewModel(service: service)
        let surface = HouseholdSurface(viewModel: viewModel)
        try await surface.inspect().scrollView().callTask()
        XCTAssertNoThrow(try surface.inspect().find(text: "@alice"))
        await viewModel.loadNextMemberHouseholds()
        XCTAssertTrue(service.membershipCalls.isEmpty)
        let section = try surface.inspect().find(HouseholdMembershipSectionView.self).actualView()
        XCTAssertTrue(section.section.hasMore)
        service.paginatedMembershipHandler = { id, cursor in
            XCTAssertEqual(id, home.id)
            XCTAssertEqual(cursor, "members+/=")
            return .init(results: [makeHouseholdMembership(id: "second", householdId: id, username: "bob")])
        }
        await section.loadNextPage()
        XCTAssertEqual(service.membershipCalls[home.id], 1)
        XCTAssertNoThrow(try surface.inspect().find(text: "@alice"))
        XCTAssertNoThrow(try surface.inspect().find(text: "@bob"))
    }

    func testMembershipPreviewPredatingAConsentChangeIsReadAgain() async {
        let service = HouseholdServiceStub()
        let first = makeHousehold(id: "first", ownerId: "owner")
        let second = makeHousehold(id: "second", ownerId: "owner")
        service.memberHouseholdPages[nil] = HouseholdPage(
            results: [first], pageInfo: .init(hasNextPage: true, endCursor: "next"),
            membershipPages: [first.id: makeAccessPage(householdId: first.id, granted: false)]
        )
        let model = makeHouseholdViewModel(service: service)
        await model.load()
        service.householdHandler = { [weak model] _, _ in
            await model?.setFinancialAccess(true, membershipId: "member-first", householdId: first.id)
            return HouseholdPage(
                results: [second], pageInfo: .init(hasNextPage: false),
                membershipPages: [second.id: makeAccessPage(householdId: second.id, granted: false)]
            )
        }
        service.membershipPages[second.id] = makeAccessPage(householdId: second.id, granted: true)
        await model.loadNextMemberHouseholds()
        XCTAssertEqual(service.membershipCalls, [second.id: 1])
        XCTAssertEqual(model.sections.map { $0.members.first?.financialAccessGranted }, [true, true])
    }

    func testOwnedAndMemberOnlySectionsRenderNativeLabelsAndReadOnlyActions() throws {
        let owned = makeHousehold(id: "owned", ownerId: "owner")
        let memberOnly = makeHousehold(id: "member-only", ownerId: "other")
        let viewModel = makeHouseholdViewModel()
        viewModel.ownedHousehold = owned
        setLoadedMemberHouseholds([memberOnly], on: viewModel)
        viewModel.sections = [
            makeSection(
                household: owned,
                members: [makeHouseholdMembership(id: "owned-member", householdId: owned.id)],
                isOwned: true
            ),
            makeSection(
                household: memberOnly,
                members: [makeHouseholdMembership(
                    id: "00000000-0000-7000-8000-000000000201",
                    householdId: memberOnly.id,
                    username: nil,
                    relationship: " "
                )],
                isOwned: false
            )
        ]
        let sut = HouseholdSurface(viewModel: viewModel)

        XCTAssertNoThrow(try sut.inspect().find(text: "@alice"))
        XCTAssertNoThrow(try sut.inspect().find(text: "Household member"))
        XCTAssertNoThrow(try sut.inspect().find(text: "spouse"))
        XCTAssertNoThrow(try sut.inspect().find(text: "Read only"))
        XCTAssertThrowsError(try sut.inspect().find(text: "00000000-0000-7000-8000-000000000201"))
        XCTAssertEqual(try sut.inspect().findAll(ViewType.Button.self).count, 1)
    }

    func testMembershipErrorRendersRetryWithoutHidingSuccessfulSection() throws {
        let owned = makeHousehold(id: "owned", ownerId: "owner")
        let other = makeHousehold(id: "other", ownerId: "other")
        let viewModel = makeHouseholdViewModel()
        viewModel.ownedHousehold = owned
        setLoadedMemberHouseholds([other], on: viewModel)
        viewModel.sections = [
            makeSection(
                household: owned,
                members: [makeHouseholdMembership(id: "visible", householdId: owned.id)],
                isOwned: true
            ),
            HouseholdMembershipSection(
                household: other,
                members: [],
                isLoading: false,
                errorMessage: .verbatim("Members failed"),
                isOwned: false
            )
        ]
        let sut = HouseholdSurface(viewModel: viewModel)

        XCTAssertNoThrow(try sut.inspect().find(text: "@alice"))
        XCTAssertNoThrow(try sut.inspect().find(text: "Members failed"))
        let controls = try sut.inspect().findAll(HouseholdMembershipSectionView.self)
        XCTAssertNoThrow(try controls[1].find(HybridPaginationControl.self).actualView().inspect()
            .find(button: "Try Again"))
    }

    func testEmptyOwnedStateOffersCreateEvenWithMemberOnlyHouseholds() async throws {
        let household = makeHousehold(id: "member-only", ownerId: "other")
        let service = HouseholdServiceStub()
        service.ownedHouseholdPage = HouseholdPage(results: [])
        service.memberHouseholdPages[nil] = HouseholdPage(results: [household])
        let viewModel = makeHouseholdViewModel(service: service)
        await viewModel.load()
        let sut = HouseholdSurface(viewModel: viewModel)

        XCTAssertNoThrow(try sut.inspect().find(text: "Household you belong to"))
        XCTAssertNoThrow(try sut.inspect().find(button: "Create household"))
    }

    func testCreationExplainsHouseholdAndIndividualLimits() async throws {
        for (code, expected) in [
            ("HOUSEHOLD_LIMIT_REACHED", "You can't create another household."),
            (
                "INDIVIDUAL_HOUSEHOLD_LIMIT_REACHED",
                "You can't create a household because you belong to too many households."
            ),
            ("HOUSEHOLD_MEMBER_LIMIT_REACHED", "This household can't take another member.")
        ] {
            let service = HouseholdServiceStub()
            let model = makeHouseholdViewModel(service: service)
            await model.load()
            let finished = expectation(description: "Create returned")
            service.onCreate = { [weak model] in
                withObservationTracking {
                    _ = model?.isCreating
                } onChange: {
                    finished.fulfill()
                }
                throw VouchaError.api(statusCode: 409, preconditionCode: code)
            }
            let surface = HouseholdSurface(viewModel: model)
            try surface.inspect().find(button: "Create household").tap()
            await fulfillment(of: [finished], timeout: 2)
            XCTAssertNoThrow(try surface.inspect().find(text: expected))
            XCTAssertTrue(model.canCreateHousehold)
            XCTAssertEqual(service.createCalls, 1)
        }
    }

    func testForwardHouseholdAndMembershipPagesRenderHybridControls() throws {
        let owned = makeHousehold(id: "owned", ownerId: "owner")
        let viewModel = makeHouseholdViewModel()
        viewModel.ownedHousehold = owned
        var householdPagination = CursorPaginationState<Household>()
        let householdRequest = try XCTUnwrap(householdPagination.beginInitialPageIfNeeded())
        householdPagination.complete(
            householdRequest,
            items: [makeHousehold(id: "member", ownerId: "other")],
            endCursor: "household-next",
            hasNextPage: true
        )
        viewModel.memberHouseholdPagination = householdPagination
        var ownedSection = makeSection(household: owned, members: [], isOwned: true)
        let membershipRequest = try XCTUnwrap(ownedSection.beginInitialPageIfNeeded())
        ownedSection.complete(
            membershipRequest,
            page: HouseholdMembershipPage(
                results: [makeHouseholdMembership(id: "first", householdId: owned.id)],
                pageInfo: .init(hasNextPage: true, endCursor: "membership-next")
            ),
            excluding: []
        )
        viewModel.sections = [ownedSection]
        let sut = HouseholdSurface(viewModel: viewModel)

        XCTAssertGreaterThanOrEqual(try sut.inspect().findAll(ViewType.Button.self).count, 2)
    }

    private func makeSection(
        household: Household,
        members: [HouseholdMembership],
        isOwned: Bool
    ) -> HouseholdMembershipSection {
        HouseholdMembershipSection(
            household: household,
            members: members,
            isLoading: false,
            errorMessage: nil,
            isOwned: isOwned
        )
    }
}
