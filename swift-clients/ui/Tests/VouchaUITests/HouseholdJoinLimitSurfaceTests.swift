import Foundation
import Observation
import ViewInspector
import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class HouseholdJoinLimitSurfaceTests: XCTestCase {
    func testJoinLimitKeepsPendingInvitationActionable() async throws {
        for (code, expected) in [
            ("INDIVIDUAL_HOUSEHOLD_LIMIT_REACHED", "You can't join another household."),
            ("HOUSEHOLD_MEMBER_LIMIT_REACHED", "This household can't take another member.")
        ] {
            let service = InvitationServiceStub()
            let model = HouseholdInvitationsViewModel(service: service)
            let invitation = try invitationFixture()
            model.pagination = CursorPaginationState(items: [invitation])
            let finished = expectation(description: "Invitation refusal handled")
            service.onUpdate = { [weak model] in
                withObservationTracking {
                    _ = model?.busyIds
                } onChange: {
                    finished.fulfill()
                }
                throw VouchaError.api(statusCode: 409, preconditionCode: code)
            }
            let surface = HouseholdInvitationsSurface(viewModel: model)
            try surface.inspect().find(button: "Accept").tap()
            await fulfillment(of: [finished], timeout: 2)
            XCTAssertNoThrow(try surface.inspect().find(text: expected))
            XCTAssertFalse(try surface.inspect().find(button: "Accept").isDisabled())
            XCTAssertEqual(service.actions, ["accept:\(invitation.id)"])
        }
    }
}
