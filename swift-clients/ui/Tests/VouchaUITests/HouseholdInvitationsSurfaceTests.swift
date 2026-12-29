import Foundation
import Observation
import ViewInspector
import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class HouseholdInvitationsSurfaceTests: XCTestCase {
    func testSentFormShowsUsernameRelationshipAndInvitationIdentity() throws {
        let model = HouseholdInvitationsViewModel(service: InvitationServiceStub(), householdId: "owned")
        model.pagination = try CursorPaginationState(items: [invitationFixture()])
        let surface = HouseholdInvitationsSurface(viewModel: model)
        XCTAssertNoThrow(try surface.inspect().find(text: "Invitation for @household-invitee"))
        XCTAssertNoThrow(try surface.inspect().find(text: "partner"))
        XCTAssertNoThrow(try surface.inspect().find(button: "Revoke invitation"))
        XCTAssertEqual(try surface.inspect().findAll(ViewType.TextField.self).count, 2)
        XCTAssertTrue(try surface.inspect().find(button: "Send invitation").isDisabled())
        try surface.inspect().findAll(ViewType.TextField.self)[0].setInput("alice")
        try surface.inspect().findAll(ViewType.TextField.self)[1].setInput("partner")
        XCTAssertEqual(model.username, "alice")
        XCTAssertEqual(model.relationship, "partner")
        XCTAssertFalse(try surface.inspect().find(button: "Send invitation").isDisabled())
        XCTAssertThrowsError(try surface.inspect().find(button: "Accept"))
    }

    func testReceivedOwnerAndOtherInviterUseUsernamesAndFallbackNeverIds() throws {
        let ownerInvitation = try invitationFixture()
        let otherInvitation = try invitationFixture(edits: [
            "id": "other", "invited_by_id": "admin-id",
            "invited_by": ["id": "admin-id", "username": "admin"],
            "household_owner": ["id": "private-owner-id", "username": NSNull()],
            "relationship": NSNull()
        ])
        let model = HouseholdInvitationsViewModel(service: InvitationServiceStub())
        model.pagination = CursorPaginationState(items: [ownerInvitation, otherInvitation])
        let surface = HouseholdInvitationsSurface(viewModel: model)
        XCTAssertNoThrow(try surface.inspect().find(text: "Invited by @household-owner"))
        XCTAssertNoThrow(try surface.inspect().find(text: "Invited by @admin to A Vouchington member's household"))
        XCTAssertThrowsError(try surface.inspect().find(text: "private-owner-id"))
        XCTAssertNoThrow(try surface.inspect().find(button: "Accept"))
        XCTAssertNoThrow(try surface.inspect().find(button: "Decline"))
        XCTAssertThrowsError(try surface.inspect().find(ViewType.TextField.self))
        XCTAssertThrowsError(try surface.inspect().find(button: "Revoke invitation"))
    }

    func testEmptyLoadingErrorAndMutationFeedbackRender() async throws {
        let service = InvitationServiceStub()
        let model = HouseholdInvitationsViewModel(service: service)
        let surface = HouseholdInvitationsSurface(viewModel: model)
        try await surface.inspect().vStack().callTask()
        XCTAssertNoThrow(try surface.inspect().find(text: "No pending invitations."))
        model.pagination.reset()
        _ = model.pagination.beginNextPage()
        XCTAssertNoThrow(try surface.inspect().find(ViewType.ProgressView.self))
        model.pagination.reset()
        service.error = HouseholdTestError.failed
        await model.load()
        XCTAssertNoThrow(try surface.inspect().find(button: "Retry"))
        model.message = .settingsHouseholdInvitationsInvitationUpdateFailed
        XCTAssertNoThrow(try surface.inspect().find(text: "The invitation could not be updated."))
    }

    func testRenderedAcceptDeclineAndRevokeActionsDispatch() async throws {
        for action in ["Accept", "Decline", "Revoke invitation"] {
            let service = InvitationServiceStub()
            service.membership = makeHouseholdMembership(id: "new-member", householdId: "owned")
            let invitation = try invitationFixture()
            let model = HouseholdInvitationsViewModel(
                service: service,
                householdId: action == "Revoke invitation" ? "owned" : nil
            )
            model.pagination = CursorPaginationState(items: [invitation])
            let completed = expectation(description: "Invitation action dispatched")
            service.onUpdate = { completed.fulfill() }
            var accepted = false
            let surface = HouseholdInvitationsSurface(viewModel: model, reloadHouseholds: { accepted = true })
            try surface.inspect().find(button: action).tap()
            await fulfillment(of: [completed], timeout: 2)
            XCTAssertEqual(service.actions.count, 1)
            XCTAssertTrue(model.invitations.isEmpty)
            XCTAssertTrue(model.busyIds.isEmpty)
            XCTAssertEqual(accepted, action == "Accept")
        }
    }

    func testStaleDecisionRemovesOnlyThatRowAndReloadsHouseholds() async throws {
        for button in ["Accept", "Decline", "Revoke invitation"] {
            let service = InvitationServiceStub()
            service.error = VouchaError.api(statusCode: 409, preconditionCode: "HOUSEHOLD_INVITATION_NOT_PENDING")
            let model = HouseholdInvitationsViewModel(
                service: service, householdId: button == "Revoke invitation" ? "owned" : nil
            )
            let invitation = try invitationFixture()
            model.pagination = try CursorPaginationState(items: [
                invitation, invitationFixture(edits: ["id": "other"])
            ])
            let refreshed = expectation(description: "Households reloaded")
            let surface = HouseholdInvitationsSurface(viewModel: model) { refreshed.fulfill() }
            try surface.inspect().find(button: button).tap()
            await fulfillment(of: [refreshed], timeout: 2)
            XCTAssertEqual(model.invitations.map(\.id), ["other"])
            XCTAssertEqual(service.actions.count, 1)
            XCTAssertNoThrow(try surface.inspect().find(text: "This invitation was already answered or revoked."))
        }
    }

    func testFailedRefreshAfterStaleRevokeKeepsTheSentFormMounted() async throws {
        let households = HouseholdServiceStub()
        households.ownedHouseholdPage = HouseholdPage(results: [makeHousehold(id: "owned", ownerId: "me")])
        households.membershipPages["owned"] = HouseholdMembershipPage(results: [
            makeHouseholdMembership(id: "member", householdId: "owned")
        ])
        let household = HouseholdViewModel(service: households)
        await household.load()
        let service = InvitationServiceStub()
        let model = HouseholdInvitationsViewModel(service: service, householdId: household.ownedHousehold?.id)
        model.pagination = try CursorPaginationState(items: [invitationFixture()])
        model.username = "guest"
        service.error = VouchaError.api(statusCode: 409, preconditionCode: "HOUSEHOLD_INVITATION_NOT_PENDING")
        households.ownedHouseholdError = HouseholdTestError.failed
        let surface = HouseholdInvitationsSurface(viewModel: model)
        let invitation = try XCTUnwrap(model.invitations.first)
        await model.update(invitation, action: .revoke) { await household.load() }
        XCTAssertEqual(household.ownedHousehold?.id, "owned")
        XCTAssertEqual(household.sections.first?.members.map(\.id), ["member"])
        XCTAssertNotNil(household.errorMessage)
        XCTAssertEqual(model.username, "guest")
        XCTAssertNoThrow(try surface.inspect().find(text: "This invitation was already answered or revoked."))
        households.ownedHouseholdError = nil
        households.ownedHouseholdPage = HouseholdPage(results: [])
        await household.load()
        XCTAssertNil(household.ownedHousehold)
    }

    func testSendExplainsConflictsAndKeepsTheRequestedRelationship() async throws {
        for (code, feedback) in [
            ("HOUSEHOLD_INVITATION_SELF", "You can’t invite yourself."),
            ("HOUSEHOLD_INVITEE_ALREADY_MEMBER", "This person already belongs to the household."),
            ("", "An invitation is already pending. Revoke it before sending one with a different relationship.")
        ] {
            let service = InvitationServiceStub()
            if !code.isEmpty {
                let status = code == "HOUSEHOLD_INVITATION_SELF" ? 422 : 409
                service.error = VouchaError.api(statusCode: status, preconditionCode: code)
            }
            service.response = try invitationFixture()
            let model = HouseholdInvitationsViewModel(service: service, householdId: "owned")
            let surface = HouseholdInvitationsSurface(viewModel: model)
            let fields = try surface.inspect().findAll(ViewType.TextField.self)
            try fields[0].setInput("alice")
            try fields[1].setInput(" sibling ")
            let completed = expectation(description: "Send feedback available")
            service.onInvite = { [weak model] in
                withObservationTracking {
                    _ = model?.isSending
                } onChange: {
                    completed.fulfill()
                }
            }
            try surface.inspect().find(button: "Send invitation").tap()
            await fulfillment(of: [completed], timeout: 2)
            XCTAssertEqual(service.sentArguments?.2, "sibling")
            XCTAssertEqual(try fields[0].input(), "alice")
            XCTAssertEqual(try fields[1].input(), " sibling ")
            XCTAssertNoThrow(try surface.inspect().find(text: feedback))
            if code.isEmpty { XCTAssertNoThrow(try surface.inspect().find(text: "partner")) }
        }
    }

    func testRenderedSendRetryAndLoadMoreDispatch() async throws {
        let service = InvitationServiceStub()
        service.response = try invitationFixture()
        let model = HouseholdInvitationsViewModel(service: service, householdId: "owned")
        model.username = "alice"
        let surface = HouseholdInvitationsSurface(viewModel: model)
        let sent = expectation(description: "Sent invitation list reloaded")
        service.onLoad = {
            sent.fulfill()
            return HouseholdInvitationPage(results: [])
        }
        try surface.inspect().find(button: "Send invitation").tap()
        await fulfillment(of: [sent], timeout: 2)
        XCTAssertEqual(service.sentArguments?.1, "alice")
        service.onLoad = nil
        model.pagination.reset()
        service.error = HouseholdTestError.failed
        await model.load()
        let retried = expectation(description: "List retried")
        service.onLoad = {
            retried.fulfill()
            return HouseholdInvitationPage(results: [], pageInfo: .init(hasNextPage: true, endCursor: "next"))
        }
        try surface.inspect().find(button: "Retry").tap()
        await fulfillment(of: [retried], timeout: 2)
        XCTAssertNil(model.pagination.lastError)
        let more = expectation(description: "Next page loaded")
        service.onLoad = {
            more.fulfill()
            return HouseholdInvitationPage(results: [])
        }
        try surface.inspect().find(button: "Load more invitations").tap()
        await fulfillment(of: [more], timeout: 2)
        XCTAssertEqual(service.requests.last?.1, "next")
    }
}
