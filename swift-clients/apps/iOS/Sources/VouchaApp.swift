import SwiftUI
import VouchaAuth
import VouchaDesignSystem
import VouchaFeatures

@main
struct VouchaApp: App {
    @State
    private var factory: ViewModelFactory

    init() {
        SentryAppSupport.startIfConfigured()
        _factory = State(initialValue: ViewModelFactory.makeDefault())
    }

    var body: some Scene {
        WindowGroup {
            AppLaunchContent(viewModelFactory: factory)
                .environment(\.membershipRestore, AppleMembershipRestore.action)
        }
    }
}
