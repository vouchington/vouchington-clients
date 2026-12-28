import Foundation

@main
enum VerifyArchiveConfig {
    static func main() {
        guard CommandLine.arguments.count == 2,
              let expected = ProcessInfo.processInfo.environment["EXPECTED_TURNSTILE_SITE_KEY"],
              let data = try? Data(contentsOf: URL(fileURLWithPath: CommandLine.arguments[1])),
              ArchiveConfigVerification.matches(data, expectedKey: expected)
        else {
            FileHandle.standardError.write(Data("Archived API or Turnstile configuration failed verification.\n".utf8))
            exit(1)
        }
    }
}
