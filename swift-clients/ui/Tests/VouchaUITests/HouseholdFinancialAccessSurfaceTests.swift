import ViewInspector
@testable import VouchaFeatures
import XCTest

@MainActor
final class HouseholdFinancialAccessSurfaceTests: XCTestCase {
    func testAMemberSeesTheirStateAndChangesItFromTheControl() async throws {
        let context = await makeFinancialAccessContext(granted: false)
        context.viewModel.sections = [makeAccessSection(id: "first", ownerId: "owner", granted: false, isOwned: false)]
        let sut = HouseholdSurface(viewModel: context.viewModel)

        XCTAssertNoThrow(try sut.inspect().find(text:
            "The household owner cannot see or change your financial profile. If you allow access, "
                + "they can do both, and add approved cards and rewards statuses to it."))
        try sut.inspect().find(button: "Allow access").tap()
        for _ in 0 ..< 1_000 where context.viewModel.financialAccessNotices["first"] == nil {
            await Task.yield()
        }

        XCTAssertEqual(context.service.financialAccessCalls, ["first:true"])
        XCTAssertNoThrow(try sut.inspect().find(button: "Remove access"))
        XCTAssertNoThrow(try sut.inspect().find(text: "Access allowed"))
    }

    func testAFailedChangeShowsTheUpdateError() async throws {
        let context = await makeFinancialAccessContext(granted: true)
        context.viewModel.financialAccessNotices["first"] = .failed(detail: .verbatim("Account suspended"))
        let sut = HouseholdSurface(viewModel: context.viewModel)

        XCTAssertNoThrow(try sut.inspect().find(text: "Could not update access to your financial profile"))
        XCTAssertNoThrow(try sut.inspect().find(text: "Account suspended"))
    }

    func testTheOwnerSeesEachStateWithoutAControl() throws {
        let viewModel = makeHouseholdViewModel()
        viewModel.sections = [
            makeAccessSection(id: "allowed", ownerId: "me", granted: true, isOwned: true),
            makeAccessSection(id: "refused", ownerId: "me", granted: false, isOwned: true)
        ]
        let sut = HouseholdSurface(viewModel: viewModel)

        XCTAssertNoThrow(try sut.inspect().find(text: "Allows you to see and change their financial profile"))
        XCTAssertNoThrow(try sut.inspect().find(text: "Has not allowed access to their financial profile"))
        XCTAssertThrowsError(try sut.inspect().find(button: "Allow access"))
        XCTAssertThrowsError(try sut.inspect().find(button: "Remove access"))
    }

    func testAnotherMembersRowShowsNoStateOrControl() throws {
        let viewModel = makeHouseholdViewModel()
        viewModel.sections = [makeAccessSection(id: "first", ownerId: "owner", granted: nil, isOwned: false)]
        let sut = HouseholdSurface(viewModel: viewModel)

        XCTAssertNoThrow(try sut.inspect().find(text: "@alice"))
        XCTAssertEqual(try sut.inspect().findAll(HouseholdFinancialAccessView.self).count, 0)
    }
}
