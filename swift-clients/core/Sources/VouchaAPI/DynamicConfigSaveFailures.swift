import Foundation
import VouchaCore

/// The server rejected a save because the stored values no longer match the ones sent as `expected`.
public struct DynamicConfigConflictFailure: Error, Sendable, Equatable {
    public let current: [String: DynamicConfigValue]

    private struct Body: Decodable {
        let current: [String: DynamicConfigValue]
    }

    static func check(statusCode: Int, code: String?, data: Data) throws {
        guard statusCode == 409, code == "DYNAMIC_CONFIG_CONFLICT",
              let body = try? JSONDecoder().decode(Body.self, from: data)
        else { return }
        throw DynamicConfigConflictFailure(current: body.current)
    }
}

public enum DynamicConfigSaveFailure {
    /// The write was applied, so it must not be sent again.
    public static func isSavedWithoutHistory(_ error: any Error) -> Bool {
        guard case let VouchaError.api(statusCode, code) = error else { return false }
        return statusCode == 500 && code == "DYNAMIC_CONFIG_SAVED_WITHOUT_HISTORY"
    }
}
