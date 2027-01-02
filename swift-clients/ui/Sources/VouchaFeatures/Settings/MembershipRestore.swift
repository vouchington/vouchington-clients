import SwiftUI
import VouchaAPI
import VouchaLocalization
import VouchaModels

public struct MembershipRestore: Sendable {
    public enum Outcome: Sendable {
        case empty, submitted, incomplete(AppleRestoreFailure)

        var message: UiMessageKey {
            switch self {
            case .empty: .nativeMembershipRestoreEmpty
            case .submitted: .nativeMembershipRestoreSubmitted
            case .incomplete(.network): .extractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233
            case .incomplete(.rateLimited): .sharedRateLimitRetryLater
            case .incomplete(.unavailable): .extractedCommunitiesPersonalEvalsUnavailable
            case .incomplete: .nativeMembershipRestoreFailed
            }
        }
    }

    public typealias Run = @MainActor @Sendable (
        APIClient, String, UInt64, [MembershipCatalogProduct], @MainActor @Sendable (NativeMembershipOverview) -> Void
    ) async throws -> (Outcome, NativeMembershipOverview)

    let run: Run

    public init(run: @escaping Run) {
        self.run = run
    }
}

private enum MembershipRestoreKey: EnvironmentKey {
    static let defaultValue: MembershipRestore? = nil
}

public extension EnvironmentValues {
    var membershipRestore: MembershipRestore? {
        get { self[MembershipRestoreKey.self] }
        set { self[MembershipRestoreKey.self] = newValue }
    }
}

struct MembershipRestoreButton: View {
    @Environment(\.locale)
    private var locale
    let model: SettingsViewModel
    let action: MembershipRestore

    var body: some View {
        Button {
            guard model.restoreTask == nil else { return }
            model.restoreTask = Task {
                defer { model.restoreTask = nil }
                guard !Task.isCancelled else { return }
                await model.restoreMembership(action)
            }
        } label: {
            Text(UiMessages.string(
                model.restoreInFlight ? .nativeMembershipRestoreInProgress : .nativeMembershipRestorePurchases,
                locale: locale
            ))
        }
        .disabled(model.restoreInFlight)
        .accessibilityIdentifier("restore-apple-purchases")
    }
}

extension SettingsViewModel {
    var canRestoreMembership: Bool {
        guard case .loaded = state, membershipOverview != nil, !membershipSnapshotIsStale,
              identity != nil else { return false }
        return Self.allowsTestRestore(applePrices.products)
    }

    private static func allowsTestRestore(_ products: [MembershipCatalogProduct]) -> Bool {
        let providers = products.flatMap(\.providers).filter(AppleMembershipApplication.ios.matches)
        return !providers.isEmpty && providers.allSatisfy { $0.environment == "test" && !$0.productId.isEmpty }
    }

    private func applyRestoreOverview(_ overview: NativeMembershipOverview) {
        membershipOverview = overview
        membership = overview.membership
        membershipSnapshotIsStale = false
    }

    func restoreMembership(_ action: MembershipRestore) async {
        guard canRestoreMembership, !restoreInFlight, let client, let account = identity?.id else { return }
        let epoch = client.sessionEpoch
        let generation = settingsLoadGeneration
        @MainActor
        func current() -> Bool {
            !Task.isCancelled && client.sessionEpoch == epoch && identity?.id == account &&
                generation == settingsLoadGeneration
        }

        restoreInFlight = true
        statusMessage = nil
        defer { restoreInFlight = false }
        do {
            let plans: MembershipPlansResponse = try await client.send(.membershipPlans, expectedSessionEpoch: epoch)
            guard current(), canRestoreMembership else { return }
            guard Self.allowsTestRestore(plans.products) else {
                applePrices = AppleMembershipPrices(products: plans.products)
                membershipCatalog = plans
                AppleRestoreFailure.catalogChanged.record()
                statusMessage = .message(.nativeMembershipRestoreFailed)
                return
            }
            let (outcome, refreshed) = try await action.run(client, account, epoch, plans.products) { overview in
                guard current() else { return }
                self.applyRestoreOverview(overview)
            }
            guard current() else { return }
            applyRestoreOverview(refreshed)
            statusMessage = .message(outcome.message)
        } catch {
            guard current(), let failure = AppleRestoreFailure(classifying: error) else { return }
            failure.record()
            statusMessage = .message(MembershipRestore.Outcome.incomplete(failure).message)
        }
    }
}
