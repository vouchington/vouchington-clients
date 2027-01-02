import Foundation
import StoreKit
import UIKit
import VouchaModels

/// One explicit purchase of the product whose price the customer reviewed.
@MainActor
final class AppleMembershipStore: MembershipStoreAdapter {
    enum Interruption: Error {
        case cancelled, pending, unknown
    }

    private weak var scene: UIWindowScene?
    private let product: Product
    private let transport: any MembershipPurchaseTransport

    init(scene: UIWindowScene, product: Product, transport: any MembershipPurchaseTransport) {
        self.scene = scene
        self.product = product
        self.transport = transport
    }

    func purchase(launch: DecodedJSONValue) async throws -> MembershipStorePurchase {
        guard case let .object(fields) = launch,
              case .string("apple_app_store") = fields["kind"],
              case let .string(productID) = fields["product_id"], productID == product.id,
              case let .string(rawToken) = fields["app_account_token"],
              let token = UUID(uuidString: rawToken), product.type == .autoRenewable else {
            throw MembershipPurchaseError.unexpectedResponse
        }
        guard let scene, scene.activationState == .foregroundActive, AppStore.canMakePayments else {
            throw MembershipPurchaseError.storeUnavailableBeforePayment
        }
        try transport.checkSession()
        switch try await product.purchase(confirmIn: scene, options: [.appAccountToken(token)]) {
        case .userCancelled:
            throw Interruption.cancelled
        case .pending:
            throw Interruption.pending
        case let .success(result):
            let transaction = result.unsafePayloadValue
            guard transaction.productID == product.id, transaction.appAccountToken == token else {
                throw MembershipPurchaseError.unexpectedResponse
            }
            // Both verification outcomes go to the server. Neither grants access on the device.
            return MembershipStorePurchase(
                transactionIdentity: String(transaction.id),
                evidence: .object(["signed_transaction_info": .string(result.jwsRepresentation)])
            ) {
                await transaction.finish()
            }
        @unknown default:
            throw Interruption.unknown
        }
    }
}
