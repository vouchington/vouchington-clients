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
