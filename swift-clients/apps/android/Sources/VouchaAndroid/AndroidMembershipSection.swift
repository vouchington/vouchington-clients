import SwiftUI
import VouchaLocalization

struct AndroidMembershipSection: View {
    let model: AndroidMembershipModel
    @Environment(\.locale)
    private var locale
    @State
    private var refresh = 0

    var body: some View {
        Section(message(.nativeSwiftMembershipMembership)) {
            if model.busy {
                ProgressView()
            } else if model.failed {
                Text(message(.nativeSwiftMembershipNativeBillingUnavailable))
                Button(message(.nativeCommonRetry)) { refresh += 1 }
            } else if let plan = model.plan, let status = model.status {
                Text(UiMessages.string(
                    .nativeSwiftMembershipCurrentPlanSummary,
                    parameters: ["plan": message(plan), "state": message(status)],
                    locale: locale
                ))
            }
        }
        .task(id: refresh) { await model.load() }
        .onDisappear { model.reset() }
    }

    private func message(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: locale)
    }
}
