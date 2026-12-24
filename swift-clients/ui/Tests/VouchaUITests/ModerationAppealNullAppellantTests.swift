import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

/// The server sends no appellant for an appeal about an anonymous post.
@MainActor
final class ModerationAppealNullAppellantTests: NativeRouteSurfaceViewModelTestCase {
    private typealias Support = ModerationAppealsTestSupport

    func testModeratorOpensDraftsApprovesSendsAndResolvesAnAppealWithoutAnAppellant() async throws {
        let path = "/api/v1/appeals/appeal-1"
        CannedFeedURLProtocol.handlers["/api/v1/appeals"] = (
            Support.staffList([Support.appeal(appellantUserId: nil)]), 200
        )
        let viewModel = try ModerationAppealsViewModel(
            client: makeClient(), isSignedIn: true, isAdministrator: true, isSiteModerator: false
        )
        await viewModel.load()
        XCTAssertNil(viewModel.summaryPagination.items.first?.appellant)
        await Support.openDetails(in: viewModel)
        XCTAssertNil(viewModel.appeals.first?.appellantUserId)

        viewModel.setDraft("Human response", for: viewModel.appeals[0])
        CannedFeedURLProtocol.handlers[path] = reply(publicResponse: "Human response")
        let didSave = await viewModel.saveDraft(for: viewModel.appeals[0])
        XCTAssertTrue(didSave)

        CannedFeedURLProtocol.handlers[path + "/approval"] = reply(
            publicResponse: "Human response", approvedAt: "2026-07-01T11:00:00Z"
        )
        await viewModel.approve(viewModel.appeals[0])
        XCTAssertNotNil(viewModel.appeals[0].approvedAt)

        CannedFeedURLProtocol.handlers[path + "/delivery"] = reply(
            publicResponse: "Human response", approvedAt: "2026-07-01T11:00:00Z", sentAt: "2026-07-01T12:00:00Z"
        )
        await viewModel.send(viewModel.appeals[0])
        XCTAssertNotNil(viewModel.appeals[0].sentAt)

        CannedFeedURLProtocol.handlers[path + "/resolution"] = reply(
            status: "resolved", publicResponse: "Human response", approvedAt: "2026-07-01T11:00:00Z",
            sentAt: "2026-07-01T12:00:00Z", resolvedAt: "2026-07-01T13:00:00Z", resolutionAction: "accept"
        )
        await viewModel.resolve(viewModel.appeals[0], action: .accept)

        for suffix in ["/approval", "/delivery", "/resolution"] {
            XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path + suffix), 1, suffix)
        }
        XCTAssertNil(viewModel.errorMessage)
    }

    func testSummaryRowAndCardNameAMissingAppellantAnonymous() throws {
        let list = try JSONDecoder.vouchaFixtureDecoder.decode(
            ModerationAppealListResponse.self,
            from: Support.staffList([Support.appeal(appellantUserId: nil)])
        )
        let row = try StaffModerationSummaryRow(appeal: XCTUnwrap(list.appeals.first)).inspect()
        XCTAssertNoThrow(try row.find(text: "Anonymous"))
        XCTAssertThrowsError(try row.find(text: "Deleted user"))

        let staffContext = #"{"appellant":null,"original_decision":{"actor":null,"internal_reason":null}}"#
        let viewModel = ModerationAppealsViewModel(
            client: nil, isSignedIn: true, isAdministrator: true, isSiteModerator: false
        )
        // An id beside a missing appellant is still never shown.
        for appellantUserId in [nil, "user-1"] {
            let appeal = try JSONDecoder.vouchaFixtureDecoder.decode(
                ModerationAppeal.self,
                from: Data(Support.appeal(appellantUserId: appellantUserId).replacingOccurrences(
                    of: #""is_overdue":true"#,
                    with: #""is_overdue":true,"staff_context":\#(staffContext)"#
                ).utf8)
            )
            let card = try ModerationAppealCard(viewModel: viewModel, appeal: appeal).inspect()
            XCTAssertNoThrow(try card.find(text: "Appellant Anonymous"))
            let appellantLines = try card.findAll(ViewType.Text.self).map { try $0.string() }
                .filter { $0.hasPrefix("Appellant") }
            XCTAssertEqual(appellantLines, ["Appellant Anonymous"])
        }
    }

    private func reply(
        status: String = "pending",
        publicResponse: String,
        approvedAt: String? = nil,
        sentAt: String? = nil,
        resolvedAt: String? = nil,
        resolutionAction: String? = nil
    ) -> (Data, Int) {
        (Support.envelope(Support.appeal(
            status: status, publicResponse: publicResponse, approvedAt: approvedAt, sentAt: sentAt,
            resolvedAt: resolvedAt, resolutionAction: resolutionAction, appellantUserId: nil
        )), 200)
    }
}
