import Foundation
import StoreKit
import SwiftUI
import VouchaLocalization

struct AppleSubscriptionManagement: View {
    @Environment(\.locale)
    private var nativeUiLocale
    #if os(iOS)
        @State private var showingSubscriptions = false
    #endif

    static func accountURL(runningOnMac: Bool) -> URL? {
        runningOnMac ? URL(string: "https://apps.apple.com/account/subscriptions") : nil
    }

    private var accountURL: URL? {
        #if os(iOS)
            Self.accountURL(runningOnMac: ProcessInfo.processInfo.isiOSAppOnMac)
        #else
            Self.accountURL(runningOnMac: true)
        #endif
    }

    var body: some View {
        if let accountURL {
            Link(destination: accountURL) {
                Text(UiMessages.string(.nativeSwiftCommonManage, locale: nativeUiLocale))
            }
            .accessibilityIdentifier("manage-apple-subscriptions")
        } else {
            #if os(iOS)
                Button {
                    showingSubscriptions = true
                } label: {
                    Text(UiMessages.string(.nativeSwiftCommonManage, locale: nativeUiLocale))
                }
                .accessibilityIdentifier("manage-apple-subscriptions")
                .manageSubscriptionsSheet(isPresented: $showingSubscriptions)
            #endif
        }
    }
}
