import Foundation

/// Inspect the archived app with the production resolver, without runtime overrides.
@main
enum VerifyArchiveConfig {
    static func main() {
        guard CommandLine.arguments.count == 2,
              let expected = ProcessInfo.processInfo.environment["EXPECTED_TURNSTILE_SITE_KEY"],
              let data = try? Data(contentsOf: URL(fileURLWithPath: CommandLine.arguments[1])),
              let info = try? PropertyListSerialization.propertyList(from: data, format: nil) as? [String: Any],
              info["VOUCHA_API_BASE_URL"] as? String == "https://voucha.ai",
              info["VOUCHA_TURNSTILE_SITE_KEY"] as? String == expected
        else {
            fail()
        }
        let config = AppConfig.from(environment: [:], packagedConfiguration: info.compactMapValues { $0 as? String })
        guard config.baseURL.absoluteString == "https://voucha.ai",
              TurnstileSiteKeyPolicy.resolve(config.turnstileSiteKey, configuration: .current) == .key(expected)
        else {
            fail()
        }
    }

    private static func fail() -> Never {
        FileHandle.standardError.write(Data("Archived API or Turnstile configuration failed verification.\n".utf8))
        exit(1)
    }
}
