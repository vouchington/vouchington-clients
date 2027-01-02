import SwiftUI
import VouchaLocalization

struct AndroidMembershipSection: View {
    let model: AndroidMembershipModel
    @Environment(\.locale)
    private var locale
    let retry: () -> Void
    let restore: () -> Void

    var body: some View {
        Section(message(.nativeSwiftMembershipMembership)) {
            if model.busy {
                ProgressView()
            } else if let plan = model.plan, let status = model.status {
                Text(UiMessages.string(
                    .nativeSwiftMembershipCurrentPlanSummary,
                    parameters: ["plan": message(plan), "state": message(status)],
                    locale: locale
                ))
                if model.canRestore || model.restoring {
                    Button(message(.nativeMembershipRestorePurchases), action: restore)
                        .disabled(model.restoring)
                        .accessibilityIdentifier("restore-play-purchases")
                }
            }
            if model.failed {
                Text(message(.nativeSwiftEmptyStateUnableToLoad))
                Button(message(.nativeCommonRetry), action: retry)
            }
            if let feedback = model.feedback { Text(message(feedback)) }
        }
    }

    private func message(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: locale)
    }
}
