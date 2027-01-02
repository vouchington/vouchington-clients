import Foundation
import StoreKit
import VouchaModels

/// Owned by one signed-in session. Only the explicit Restore action may prompt for credentials.
struct AppleMembershipRecovery {
    typealias Submission = Result<MembershipVerificationSubmissionResult, Error>

    private let session: MembershipPurchaseSession
    private let productIDs: Set<String>

    init(session: MembershipPurchaseSession, products: [MembershipCatalogProduct]) {
        self.session = session
        productIDs = Set(NativeMembershipCatalog.rows(in: products, for: .appleIOS).map(\.storeProductId))
    }

    func restore() async throws -> [Submission] {
        try session.checkAppleSession()
        do {
            try await AppStore.sync()
        } catch StoreKitError.userCancelled {
            throw CancellationError()
        } catch {
            try session.checkAppleSession()
            guard let cause = AppleRestoreFailure(classifying: error) else { throw CancellationError() }
            throw cause == .verification ? AppleRestoreFailure.store : cause
        }
        return try await recover()
    }

    func recover() async throws -> [Submission] {
        try session.checkAppleSession()
        var submitted: [Submission] = []
        var seen = Set<String>()
        for transactions in [Transaction.unfinished, Transaction.currentEntitlements] {
            for await result in transactions {
                try session.checkAppleSession()
                guard seen.insert(result.jwsRepresentation).inserted else { continue }
                do {
                    if let submission = try await submit(result) {
                        submitted.append(.success(submission))
                    }
                } catch is CancellationError {
                    throw CancellationError()
                } catch {
                    try session.checkAppleSession()
                    submitted.append(.failure(error))
                }
            }
        }
        try session.checkAppleSession()
        return submitted
    }

    func observeUpdates(
        onSubmission: (Submission) async -> Void
    ) async {
        for await result in Transaction.updates {
            do {
                try session.checkAppleSession()
                if let submission = try await submit(result) {
                    try session.checkAppleSession()
                    await onSubmission(.success(submission))
                }
            } catch is CancellationError {
                return
            } catch {
                guard (try? session.checkAppleSession()) != nil else { return }
                await onSubmission(.failure(error))
            }
        }
    }

    private func submit(_ result: VerificationResult<Transaction>) async throws
        -> MembershipVerificationSubmissionResult? {
        let transaction = result.unsafePayloadValue
        guard transaction.productType == .autoRenewable, productIDs.contains(transaction.productID) else { return nil }
        // A production entitlement may use the same identifier as a sandbox product.
        guard transaction.environment == .sandbox || transaction.environment == .xcode else { return nil }
        let ownership: AppleTransactionOwnership
        if transaction.ownershipType == .purchased {
            guard let token = transaction.appAccountToken else { throw AppleRestoreFailure.missingAccountToken }
            ownership = .purchased(appAccountToken: token)
        } else {
            // Only the server can establish Family Sharing eligibility from the signed evidence.
            ownership = .familyShared
        }
        let accepted = try await session.submitAppleObservation(
            transactionID: transaction.id, signedTransaction: result.jwsRepresentation, ownership: ownership
        )
        await transaction.finish()
        return accepted
    }
}
