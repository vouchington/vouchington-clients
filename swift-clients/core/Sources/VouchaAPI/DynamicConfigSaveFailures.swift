import Foundation
import VouchaCore
import VouchaModels

/// One stored setting named by a refused save.
public struct DynamicConfigSetting: Sendable, Equatable {
    public let name: String
    public let value: DynamicConfigValue

    public init(name: String, value: DynamicConfigValue) {
        self.name = name
        self.value = value
    }
}

/// The server rejected a save because the stored values no longer match the ones sent as `expected`.
public struct DynamicConfigConflictFailure: Error, Sendable, Equatable {
    /// The stored settings the server compared, in the order it sent them.
    public let current: [DynamicConfigSetting]

    public init(current: [DynamicConfigSetting]) {
        self.current = current
    }

    public func value(of field: String) -> DynamicConfigValue? {
        current.first { $0.name == field }?.value
    }

    /// Every other setting the refusal named, such as one a cross-field validator also read.
    public func related(to field: String) -> [DynamicConfigSetting] {
        current.filter { $0.name != field }
    }

    /// A value that is not a string, number, or boolean is left out rather than failing the body.
    private struct Scalar: Decodable {
        let value: DynamicConfigValue?

        init(from decoder: any Decoder) throws {
            value = try? DynamicConfigValue(from: decoder)
        }
    }

    private struct Body: Decodable {
        let current: [String: Scalar]
    }

    static func check(statusCode: Int, code: String?, data: Data) throws {
        guard statusCode == 409, code == "DYNAMIC_CONFIG_CONFLICT",
              let body = try? JSONDecoder().decode(Body.self, from: data),
              // A keyed decoder loses the member order, which the exact parser keeps.
              case let .object(root) = try? DecodedJSONValue(exactJSONData: data),
              case let .object(current) = root["current"]
        else { return }
        throw DynamicConfigConflictFailure(current: current.keys.compactMap { name in
            body.current[name]?.value.map { DynamicConfigSetting(name: name, value: $0) }
        })
    }
}

public enum DynamicConfigSaveFailure {
    /// The write was stored but is not in effect yet, so it must not be sent again.
    public static func isSavedNotApplied(_ error: any Error) -> Bool {
        guard case let VouchaError.api(statusCode, code) = error else { return false }
        return statusCode == 500 && code == "DYNAMIC_CONFIG_SAVED_NOT_APPLIED"
    }
}
