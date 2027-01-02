import Foundation
import VouchaCore
@testable import VouchaModels
import XCTest

final class MembershipRecordingStore: MembershipStoreAdapter, @unchecked Sendable {
    private(set) var launches: [DecodedJSONValue] = []
    var onLaunch: () throws -> Void = {}
    private(set) var finished: [String] = []

    func purchase(launch: DecodedJSONValue) async throws -> MembershipStorePurchase {
        launches.append(launch)
        try onLaunch()
        let evidence = try JSONDecoder().decode(
            DecodedJSONValue.self,
            from: Data(#"{"signed_transaction_info":"fixture-signed-transaction"}"#.utf8)
        )
        let id = "transaction-\(launches.count)"
        return MembershipStorePurchase(transactionIdentity: id, evidence: evidence) {
            self.finished.append(id)
        }
    }
}
