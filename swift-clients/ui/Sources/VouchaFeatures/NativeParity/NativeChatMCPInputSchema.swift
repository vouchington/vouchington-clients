import Foundation
import VouchaModels

/// The published MCP catalog's JSON Schema subset. Unknown constraints fail closed.
enum NativeChatMCPInputSchema {
    enum Failure: Error { case unsupportedSchema }

    /// Bounds the pairwise `uniqueItems` comparison. The producer advertises up to 500 follower
    /// recipients (the DynamicConfig hard max), so the bound sits just above it.
    static let maximumUniqueItems = 512

    static func validateSchema(_ root: DecodedJSONValue, output: Bool = false) throws {
        try inspect(root, root: root, depth: 0, output: output)
    }

    static func accepts(_ value: DecodedJSONValue, schema: DecodedJSONValue) throws -> Bool {
        var remainingWork = 4_096
        return try check(value, schema: schema, root: schema, depth: 0, remainingWork: &remainingWork)
    }

    /// Checks a value already accepted against `root` against one of its branches.
    static func accepts(_ value: DecodedJSONValue, branch: DecodedJSONValue, root: DecodedJSONValue) throws -> Bool {
        var remainingWork = 4_096
        return try check(value, schema: branch, root: root, depth: 0, remainingWork: &remainingWork)
    }

    /// The fields of a schema, following its local `$ref` when it has one.
    static func dereference(_ schema: DecodedJSONValue, root: DecodedJSONValue) throws -> DecodedJSONObject {
        guard case let .object(fields) = schema else { throw Failure.unsupportedSchema }
        guard case let .string(path)? = fields["$ref"] else { return fields }
        guard let name = localDefinitionName(from: path),
              case let .object(rootFields) = root,
              case let .object(definitions)? = rootFields["$defs"],
              case let .object(target)? = definitions[name] else { throw Failure.unsupportedSchema }
        return target
    }

}
