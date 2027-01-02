import StoreKit
import SwiftUI
import VouchaLocalization

struct AppleSubscriptionManagement: View {
    @Environment(\.locale)
    private var nativeUiLocale
    #if os(iOS)
        @State private var showingSubscriptions = false
    #endif

    var body: some View {
        #if os(iOS)
            Button {
                showingSubscriptions = true
            } label: {
                Text(UiMessages.string(.nativeSwiftCommonManage, locale: nativeUiLocale))
            }
            .accessibilityIdentifier("manage-apple-subscriptions")
            .manageSubscriptionsSheet(isPresented: $showingSubscriptions)
        #else
            if let url = URL(string: "https://apps.apple.com/account/subscriptions") {
                Link(destination: url) {
                    Text(UiMessages.string(.nativeSwiftCommonManage, locale: nativeUiLocale))
                }
                .accessibilityIdentifier("manage-apple-subscriptions")
            }
        #endif
    }
}
