import SwiftUI
import VouchaLocalization

struct AndroidMembershipSection: View {
    let model: AndroidMembershipModel
    @Environment(\.locale)
    private var locale
    let retry: () -> Void

    var body: some View {
        Section(message(.nativeSwiftMembershipMembership)) {
            if model.busy {
                ProgressView()
            } else if model.failed {
                Text(message(.nativeSwiftEmptyStateUnableToLoad))
                Button(message(.nativeCommonRetry), action: retry)
            } else if let plan = model.plan, let status = model.status {
                Text(UiMessages.string(
                    .nativeSwiftMembershipCurrentPlanSummary,
                    parameters: ["plan": message(plan), "state": message(status)],
                    locale: locale
                ))
            }
        }
    }

    private func message(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: locale)
    }
}
