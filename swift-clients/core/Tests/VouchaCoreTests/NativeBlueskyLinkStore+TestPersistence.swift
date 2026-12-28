import Foundation
@testable import VouchaCore
import VouchaTestSupport

extension VouchaTestSupport.UserDefaultsNativePendingState: VouchaCore.NativePendingStatePersisting {}

extension NativeBlueskyLinkStore {
    convenience init(defaults: UserDefaults) {
        self.init(
            pendingState: UserDefaultsNativePendingState(key: "nativeBlueskyPendingLink", defaults: defaults),
            resultDefaults: defaults
        )
    }
}
