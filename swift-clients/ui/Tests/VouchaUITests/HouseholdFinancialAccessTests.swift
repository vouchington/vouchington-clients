import Foundation
import VouchaCore
@testable import VouchaFeatures
@testable import VouchaModels
import XCTest

@MainActor
final class HouseholdFinancialAccessTests: XCTestCase {
    func testAllowingAndRemovingShowTheConfirmedState() async {
        let context = await makeFinancialAccessContext(granted: false)

        await context.change(true)
        XCTAssertEqual(context.granted("first"), true)
        XCTAssertEqual(context.viewModel.financialAccessNotices["first"], .changed(true))

        await context.change(false)
        XCTAssertEqual(context.granted("first"), false)
        XCTAssertEqual(context.viewModel.financialAccessNotices["first"], .changed(false))
        XCTAssertEqual(context.service.financialAccessCalls, ["first:true", "first:false"])
    }

    func testAChangeAppliesToEveryHouseholdOfTheSameOwnerOnly() async {
        let context = await makeFinancialAccessContext(granted: false)

        await context.change(true)

        XCTAssertEqual(context.granted("second"), true)
        XCTAssertEqual(context.granted("unrelated"), false)
        XCTAssertNil(context.viewModel.financialAccessNotices["second"])
    }

    func testAChangeRetiresTheNoticeOfEveryHouseholdOfTheSameOwner() async {
        let context = await makeFinancialAccessContext(granted: false)
        await context.change(true)

        await context.viewModel.setFinancialAccess(false, membershipId: "member-second", householdId: "second")

        XCTAssertNil(context.viewModel.financialAccessNotices["first"])
        XCTAssertEqual(context.viewModel.financialAccessNotices["second"], .changed(false))
    }

    func testARefusedChangeKeepsTheStateAndShowsTheReason() async {
        let context = await makeFinancialAccessContext(granted: false)
        context.service.financialAccessHandler = { _, _ in throw VouchaError.forbidden(preconditionCode: nil) }
        let reads = context.service.membershipCalls

        await context.change(true)

        XCTAssertEqual(context.granted("first"), false)
        XCTAssertEqual(context.granted("second"), false)
        XCTAssertEqual(context.service.membershipCalls, reads)
        XCTAssertEqual(
            context.viewModel.financialAccessNotices["first"],
            .failed(detail: .verbatim("You don't have permission to do this."))
        )
    }

    func testSharedHouseholdDiscoveredDuringConsentRecoveryIgnoresItsOldPreview() async {
        let service = HouseholdServiceStub()
        let first = makeHousehold(id: "first", ownerId: "owner")
        let second = makeHousehold(id: "second", ownerId: "owner")
        service.memberHouseholdPages[nil] = HouseholdPage(
            results: [first], pageInfo: .init(hasNextPage: true, endCursor: "next"),
            membershipPages: [first.id: makeAccessPage(householdId: first.id, granted: false)]
        )
        service.memberHouseholdPages["next"] = HouseholdPage(
            results: [second], pageInfo: .init(hasNextPage: false),
            membershipPages: [second.id: makeAccessPage(householdId: second.id, granted: false)]
        )
        let model = makeHouseholdViewModel(service: service)
        await model.load()
        service.financialAccessHandler = { _, _ in throw HouseholdTestError.failed }
        service.membershipHandler = { [weak model] id in
            if id == first.id { await model?.loadNextMemberHouseholds() }
            return makeAccessPage(householdId: id, granted: true)
        }
        await model.setFinancialAccess(true, membershipId: "member-first", householdId: first.id)
        XCTAssertEqual(service.membershipCalls, [first.id: 1, second.id: 1])
        XCTAssertEqual(model.sections.map { $0.members.first?.financialAccessGranted }, [true, true])
    }

    func testALostConnectionReadsTheStateAgain() async {
        let context = await makeFinancialAccessContext(granted: false)
        context.service.financialAccessHandler = { _, _ in
            context.setServerState(true)
            throw VouchaError.network(URLError(.networkConnectionLost))
        }

        await context.change(true)

        XCTAssertEqual(context.granted("first"), true)
        XCTAssertEqual(context.granted("second"), true)
        XCTAssertEqual(context.viewModel.financialAccessNotices["first"], .changed(true))
    }

    func testAnUnknownResultThatDidNotApplyReportsTheFailure() async {
        let context = await makeFinancialAccessContext(granted: true)
        context.service.financialAccessHandler = { _, _ in
            throw VouchaError.api(statusCode: 500, preconditionCode: nil)
        }

        await context.change(false)

        XCTAssertEqual(context.granted("first"), true)
        XCTAssertEqual(context.viewModel.financialAccessNotices["first"], .failed())
    }

    func testNoStateIsShownWhenTheStateCannotBeReadAgain() async {
        let context = await makeFinancialAccessContext(granted: false)
        context.service.financialAccessHandler = { _, _ in
            context.service.membershipErrors = ["first": HouseholdTestError.failed, "second": HouseholdTestError.failed]
            throw VouchaError.network(URLError(.timedOut))
        }

        await context.change(true)

        XCTAssertNil(context.granted("first"))
        XCTAssertNil(context.granted("second"))
        XCTAssertTrue(context.viewModel.sections[0].hasPaginationError)
        XCTAssertEqual(context.viewModel.financialAccessNotices["first"], .failed())
    }

    func testNullAndTheOwnersViewNeverSendAChange() async {
        let context = await makeFinancialAccessContext(granted: nil)
        await context.change(true)

        context.viewModel.sections = [makeAccessSection(id: "owned", ownerId: "me", granted: true, isOwned: true)]
        await context.viewModel.setFinancialAccess(false, membershipId: "member-owned", householdId: "owned")

        XCTAssertTrue(context.service.financialAccessCalls.isEmpty)
    }

    func testASecondChangeForTheSameOwnerWaitsAndPagesRequestedBeforeAreDropped() async {
        let context = await makeFinancialAccessContext(granted: false)
        var change: CheckedContinuation<Void, Error>?
        context.service.financialAccessHandler = { _, _ in
            try await withCheckedThrowingContinuation { change = $0 }
        }
        let first = Task { await context.change(true) }
        await waitUntil { change != nil }

        await context.viewModel.setFinancialAccess(true, membershipId: "member-second", householdId: "second")
        XCTAssertEqual(context.service.financialAccessCalls, ["first:true"])
        XCTAssertEqual(context.viewModel.financialAccessPendingOwnerIds, ["owner"])

        context.viewModel.sections[1].resetForReload()
        context.setServerState(true)
        change?.resume()
        await first.value

        XCTAssertEqual(context.granted("second"), true)
        XCTAssertTrue(context.viewModel.financialAccessPendingOwnerIds.isEmpty)
    }

    func testAnAnswerArrivingAfterAnAccountSwitchStaysWithTheAccountThatAsked() async {
        let old = await makeFinancialAccessContext(granted: false)
        var change: CheckedContinuation<Void, Error>?
        old.service.financialAccessHandler = { _, _ in
            try await withCheckedThrowingContinuation { change = $0 }
        }
        let request = Task { await old.change(true) }
        await waitUntil { change != nil }

        // The route is rebuilt per account, so the next account has its own view model.
        let next = await makeFinancialAccessContext(granted: false)
        change?.resume()
        await request.value

        XCTAssertEqual(next.granted("first"), false)
        XCTAssertTrue(next.viewModel.financialAccessNotices.isEmpty)
        XCTAssertTrue(next.service.financialAccessCalls.isEmpty)
    }

    private func waitUntil(_ condition: () -> Bool) async {
        for _ in 0 ..< 100 where !condition() {
            await Task.yield()
        }
        XCTAssertTrue(condition())
    }
}
