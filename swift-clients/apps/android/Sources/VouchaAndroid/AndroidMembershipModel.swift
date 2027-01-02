import Foundation
import Observation
import VouchaAPI
import VouchaLocalization
import VouchaModels

@Observable @MainActor
final class AndroidMembershipModel {
    private let client: APIClient
    private let userID: String
    private let epoch: UInt64
    private let currentUserID: @MainActor () -> String?
    private let read: @MainActor () async throws -> NativeMembershipOverview
    private var catalog: AndroidPlayCatalog?
    private var restoreStatus: UiMessageKey?
    private(set) var restoring = false
    private var generation = 0
    private var snapshot: NativeMembershipOverview?
    private var loadFailed = false
    private(set) var busy = false

    init(
        client: APIClient, userID: String, epoch: UInt64, currentUserID: @escaping @MainActor () -> String?,
        read: (@MainActor () async throws -> NativeMembershipOverview)? = nil
    ) {
        self.read = read ?? { try await client.send(.membershipMe, expectedSessionEpoch: epoch) }
        self.client = client
        self.userID = userID
        self.epoch = epoch
        self.currentUserID = currentUserID
    }

    private var current: Bool {
        currentUserID() == userID && client.sessionEpoch == epoch
    }

    var overview: NativeMembershipOverview? {
        current ? snapshot : nil
    }

    var failed: Bool {
        current && loadFailed
    }

    func reset() {
        generation += 1
        catalog = nil
        restoring = false
        restoreStatus = nil
        snapshot = nil
        busy = false
        loadFailed = false
    }

    func load() async {
        reset()
        guard current, !Task.isCancelled else { return }
        let token = generation
        busy = true
        defer { if generation == token { busy = false } }
        do {
            let response = try await read()
            guard generation == token, current, !Task.isCancelled else { return }
            snapshot = response
        } catch {
            guard generation == token, current, !Task.isCancelled else { return }
            loadFailed = true
        }
    }

    var canRestore: Bool {
        overview != nil && !busy && !restoring && catalog != nil
    }

    var feedback: UiMessageKey? {
        current ? restoreStatus : nil
    }

    func loadCatalog(
        using fetch: (APIClient, UInt64) async throws -> AndroidPlayCatalog? = { try await AndroidPlayCatalog.load(
            $0,
            epoch: $1
        ) }
    ) async {
        guard current, snapshot != nil, !busy, !restoring else { return }
        let token = generation
        do {
            let result = try await fetch(client, epoch)
            guard token == generation, current, !Task.isCancelled else { return }
            catalog = result
            loadFailed = false
        } catch {
            guard token == generation, current, !Task.isCancelled else { return }
            catalog = nil
            loadFailed = true
        }
    }

    func restore(
        using run: (APIClient, String, UInt64, AndroidPlayCatalog, @MainActor () async -> Void) async throws
            -> UiMessageKey = AndroidPlayRestore.run
    ) async {
        guard canRestore, let catalog, !Task.isCancelled else { return }
        let token = generation
        restoring = true
        restoreStatus = .nativeMembershipRestoreInProgress
        defer { if generation == token { restoring = false } }
        do {
            let outcome = try await run(client, userID, epoch, catalog) {
                guard token == generation, current, !Task.isCancelled, let updated = try? await read(),
                      token == generation, current, !Task.isCancelled else { return }
                snapshot = updated
            }
            guard token == generation, current, !Task.isCancelled else { return }
            let updated = try await read()
            guard token == generation, current, !Task.isCancelled else { return }
            snapshot = updated
            restoreStatus = outcome
        } catch {
            guard token == generation, current, !Task.isCancelled else { return }
            self.catalog = nil
            snapshot = nil
            loadFailed = true
            restoreStatus = .nativeMembershipRestoreFailed
        }
    }

    var plan: UiMessageKey? {
        switch overview?.visiblePlan {
        case nil: nil
        case "free": .nativeSwiftMembershipFree
        case "plus": .nativeSwiftPresentationValuesPlus
        case "pro": .nativeSwiftPresentationValuesPro
        default: .nativeSwiftMembershipNativeBillingUnavailable
        }
    }

    var status: UiMessageKey? {
        guard let overview else { return nil }
        guard let membership = overview.membership else { return .nativeSwiftMembershipNoActiveMembership }
        return switch membership.status {
        case "active":
            membership.cancelAtPeriodEnd == true
                ? .nativeSwiftMembershipActiveCancelsAtPeriodEnd : .nativeSwiftMembershipActive
        case "cancelled": .nativeSwiftMembershipCancelled
        case "expired": .nativeSwiftMembershipExpired
        case "past_due": .nativeSwiftMembershipPastDue
        case "paused": .nativeSwiftMembershipPaused
        default: .nativeSwiftMembershipNativeBillingUnavailable
        }
    }
}
