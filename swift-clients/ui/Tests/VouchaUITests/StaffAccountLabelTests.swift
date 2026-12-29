import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class StaffAccountLabelTests: XCTestCase {
    private typealias Appeals = ModerationAppealsTestSupport
    private typealias Disputes = ReviewDisputesTestSupport

    func testAppealListAndDetailDistinguishUnnamedAndDeletedAccounts() throws {
        let model = ModerationAppealsViewModel(
            client: nil, isSignedIn: true, isAdministrator: true, isSiteModerator: false
        )
        for (deleted, label) in [(false, "Unnamed user"), (true, "Deleted user")] {
            let list = try JSONDecoder.vouchaFixtureDecoder.decode(
                ModerationAppealListResponse.self,
                from: listData(Appeals.staffList([Appeals.appeal()]), deleted: deleted)
            )
            let row = try StaffModerationSummaryRow(appeal: XCTUnwrap(list.appeals.first)).inspect()
            XCTAssertNoThrow(try row.find(text: label))

            let actor = """
            {"id":"account","username":null,"is_deleted":\(
                deleted
            ),"verified_display_name":null,"profile_image_id":null}
            """
            let context = """
            {"appellant":\(actor),"original_decision":{"actor":\(actor),"internal_reason":null}}
            """
            let detail = Appeals.appeal().replacingOccurrences(
                of: #""is_overdue":true"#, with: #""is_overdue":true,"staff_context":\#(context)"#
            )
            let appeal = try JSONDecoder.vouchaFixtureDecoder.decode(ModerationAppeal.self, from: Data(detail.utf8))
            let card = try ModerationAppealCard(viewModel: model, appeal: appeal).inspect()
            XCTAssertNoThrow(try card.find(text: "Appellant \(label)"))
            XCTAssertNoThrow(try card.find(text: "Original decision by \(label)"))
        }
    }

    func testDisputeListAndDetailDistinguishUnnamedAndDeletedAccounts() throws {
        let model = ReviewDisputesViewModel(
            client: nil, isSignedIn: true, isAdministrator: true, isSiteModerator: false
        )
        for (deleted, label) in [(false, "Unnamed user"), (true, "Deleted user")] {
            let list = try JSONDecoder.vouchaFixtureDecoder.decode(
                ReviewDisputeListResponse.self,
                from: listData(Disputes.staffList([Disputes.dispute()]), deleted: deleted)
            )
            let row = try StaffModerationSummaryRow(dispute: XCTUnwrap(list.disputes.first)).inspect()
            XCTAssertNoThrow(try row.find(text: label))
            let detail = Disputes.dispute()
                .replacingOccurrences(of: #""issuer""#, with: "null")
                .replacingOccurrences(of: #""is_deleted":false"#, with: #""is_deleted":\#(deleted)"#)
            let dispute = try JSONDecoder.vouchaFixtureDecoder.decode(ReviewDispute.self, from: Data(detail.utf8))
            let card = try ReviewDisputeCard(viewModel: model, dispute: dispute).inspect()
            XCTAssertNoThrow(try card.find(text: label))
        }
    }

    private func listData(_ data: Data, deleted: Bool) -> Data {
        Data(String(decoding: data, as: UTF8.self)
            .replacingOccurrences(of: #""test-member""#, with: "null")
            .replacingOccurrences(of: #""is_deleted":false"#, with: #""is_deleted":\#(deleted)"#).utf8)
    }
}
