import Foundation

/// The server's coded 422 for an experience's structured data. `field` names what it refused, such as `result`.
public struct StructuredDataFieldFailure: Error, Sendable {
    public static let requiredCode = "STRUCTURED_DATA_FIELD_REQUIRED"
    public static let invalidCode = "STRUCTURED_DATA_INVALID"

    public let code: String
    public let field: String?

    static func check(statusCode: Int, code: String?, field: String?) throws {
        guard statusCode == 422, let code, code == requiredCode || code == invalidCode else { return }
        throw StructuredDataFieldFailure(code: code, field: field)
    }
}
