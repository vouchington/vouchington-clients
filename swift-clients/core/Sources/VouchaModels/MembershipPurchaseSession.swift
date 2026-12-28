import Foundation

public struct MembershipPurchaseSession: Sendable {
    let transport: any MembershipPurchaseTransport
    private let store: any MembershipStoreAdapter
    let outbox: MembershipEvidenceOutbox
    private let attempts = AttemptKeys()
    private let keys: any MembershipIdempotencyKeys
    let clock: any MembershipPurchaseClock
    let signals: MembershipPurchaseSignals

    /// A retry belongs to this session and only the next matching explicit purchase.
    private final class AttemptKeys: @unchecked Sendable {
        private let lock = NSLock()
        private var latest: String?
        private var retry: (NativeMembershipIntentBody, NativeMembershipStore)?

        func take(
            product: String, provider: String, surface: NativeMembershipStore, keys: any MembershipIdempotencyKeys
        ) -> NativeMembershipIntentBody {
            lock.withLock {
                let body: NativeMembershipIntentBody = if let (previous, store) = retry, previous.productId == product,
                                                          previous.provider == provider,
                                                          surface == store {
                    previous
                } else {
                    NativeMembershipIntentBody(idempotencyKey: keys.next(), productId: product, provider: provider)
                }
                retry = nil
                latest = body.idempotencyKey
                return body
            }
        }

        func remember(_ body: NativeMembershipIntentBody, surface: NativeMembershipStore) {
            lock.withLock {
                if latest == body.idempotencyKey { retry = (body, surface) }
            }
        }
    }

    public init(
        transport: any MembershipPurchaseTransport,
        store: any MembershipStoreAdapter,
        outbox: MembershipEvidenceOutbox,
        keys: any MembershipIdempotencyKeys,
        clock: any MembershipPurchaseClock,
        signals: MembershipPurchaseSignals = MembershipPurchaseSignals()
    ) {
        self.transport = transport
        self.store = store
        self.outbox = outbox
        self.keys = keys
        self.clock = clock
        self.signals = signals
    }

    public func purchase(
        productId: String,
        provider: String,
        surface: NativeMembershipStore,
        products: [MembershipCatalogProduct],
        overview: NativeMembershipOverview
    ) async throws -> MembershipPurchaseOutcome {
        try transport.checkSession()
        if let refusal = NativeMembershipCatalog.admissionRefusal(
            provider: provider,
            productId: productId,
            store: surface,
            products: products,
            overview: overview
        ) {
            return outcome(key: "", refusal: refusal)
        }
        let body = attempts.take(product: productId, provider: provider, surface: surface, keys: keys)
        let key = body.idempotencyKey
        guard !key.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            throw MembershipPurchaseError.unexpectedResponse
        }
        let intent: MembershipIntentSubmission
        do {
            intent = try await retryTransientFailure { try await transport.createIntent(body) }
        } catch where canRetry(error, immediately: false) {
            try transport.checkSession()
            attempts.remember(body, surface: surface)
            throw error
        }
        try transport.checkSession()
        switch intent {
        case let .conflict(conflict):
            return outcome(
                key: key,
                refusal: .conflict,
                eligibleAt: conflict.eligibleAt,
                destination: conflict.management.destination
            )
        case let .created(response):
            guard response.purchaseIntent.productId == productId, response.purchaseIntent.provider == provider,
                  !response.purchaseIntent.id.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
                throw MembershipPurchaseError.unexpectedResponse
            }
            return try await finish(
                request: body,
                response: response,
                surface: surface,
                products: products,
                overview: overview
            )
        }
    }

    private func finish(
        request: NativeMembershipIntentBody,
        response: NativeMembershipPurchaseIntentResponse,
        surface: NativeMembershipStore,
        products: [MembershipCatalogProduct],
        overview: NativeMembershipOverview
    ) async throws -> MembershipPurchaseOutcome {
        let intent = response.purchaseIntent
        let key = request.idempotencyKey
        if let refusal = NativeMembershipCatalog.refusal(
            for: intent,
            products: products,
            store: surface,
            overview: overview
        ) {
            return outcome(key: key, refusal: refusal)
        }
        try Task.checkCancellation()
        try transport.checkSession()
        let purchased: MembershipStorePurchase
        do {
            purchased = try await store.purchase(launch: intent.launch)
        } catch MembershipPurchaseError.storeUnavailableBeforePayment {
            try transport.checkSession()
            attempts.remember(request, surface: surface)
            throw MembershipPurchaseError.storeUnavailableBeforePayment
        }
        let body = NativeMembershipVerificationSubmission(
            evidence: purchased.evidence,
            idempotencyKey: key,
            provider: intent.provider,
            purchaseIntentId: intent.id
        )
        let saved = try outbox.save(body, transaction: purchased.transactionIdentity, scope: transport.evidenceScope)
        let accepted = try await deliver(saved)
        return try await resolve(accepted, body: saved, sheetRequested: true)
    }
}
