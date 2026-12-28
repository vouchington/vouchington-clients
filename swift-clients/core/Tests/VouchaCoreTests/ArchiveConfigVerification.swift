import Foundation
#if SWIFT_PACKAGE
    @testable import VouchaCore
#endif

/// Also compiled with the production resolver by the unsigned archive jobs.
enum ArchiveConfigVerification {
    static func matches(_ data: Data, expectedKey: String) -> Bool {
        guard let info = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any],
              info["VOUCHA_API_BASE_URL"] as? String == "https://voucha.ai",
              info["VOUCHA_TURNSTILE_SITE_KEY"] as? String == expectedKey
        else {
            return false
        }
        let config = AppConfig.from(environment: [:], packagedConfiguration: info.compactMapValues { $0 as? String })
        return config.baseURL.absoluteString == "https://voucha.ai" &&
            TurnstileSiteKeyPolicy.resolve(config.turnstileSiteKey, configuration: .release) == .key(expectedKey)
    }
}
