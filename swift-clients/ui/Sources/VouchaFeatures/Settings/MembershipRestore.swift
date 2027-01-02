import SwiftUI
import VouchaAPI
import VouchaLocalization
import VouchaModels

public struct MembershipRestore: Sendable {
    public enum Outcome: Sendable {
        case empty, submitted, incomplete
    }

    public typealias Run = @MainActor @Sendable (
        APIClient, String, UInt64, [MembershipCatalogProduct]
    ) async throws -> (Outcome, NativeMembershipOverview)

    let run: Run

    // periphery:ignore - AppleMembershipRestore constructs this in the iOS app outside the macOS index.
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
            Task { await model.restoreMembership(action) }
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

    func restoreMembership(_ action: MembershipRestore) async {
        guard canRestoreMembership, !restoreInFlight, let client, let account = identity?.id else { return }
        let epoch = client.sessionEpoch
        let generation = settingsLoadGeneration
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
                applePrices = AppleMembershipPrices()
                statusMessage = .message(.nativeMembershipRestoreFailed)
                return
            }
            let (outcome, refreshed) = try await action.run(client, account, epoch, plans.products)
            guard current() else { return }
            membershipOverview = refreshed
            membership = refreshed.membership
            membershipSnapshotIsStale = false
            statusMessage = switch outcome {
            case .empty: .message(.nativeMembershipRestoreEmpty)
            case .submitted: .message(.nativeMembershipRestoreSubmitted)
            case .incomplete: .message(.nativeMembershipRestoreFailed)
            }
        } catch is CancellationError {
            return
        } catch {
            if current() { statusMessage = .message(.nativeMembershipRestoreFailed) }
        }
    }
}
