import VouchaModels

/// The `{ option, arguments }` input schema a merged MCP tool publishes. When options take
/// different arguments, each `anyOf` branch is titled with the options that take it.
struct NativeChatMCPOptionEnvelope {
    let names: Set<String>
    private let input: DecodedJSONValue
    private let argumentSchemas: [String: DecodedJSONValue]

    /// Nil for a tool that takes its arguments directly; throws for a malformed envelope.
    static func read(_ input: DecodedJSONValue?) throws -> Self? {
        guard let input, case let .object(root) = input,
              case let .object(properties)? = root["properties"],
              let option = properties["option"], let arguments = properties["arguments"] else { return nil }
        guard isObjectSchema(root), properties.count == 2,
              case .bool(false)? = root["additionalProperties"],
              distinctStrings(root["required"]) == ["option", "arguments"],
              case let .object(choice) = option,
              let names = distinctStrings(choice["enum"]), !names.isEmpty else { throw invalid }
        return try Self(
            names: names, input: input,
            argumentSchemas: argumentSchemas(arguments, names: names, input: input)
        )
    }

    /// Checks the arguments against the set titled with the chosen option.
    func accepts(_ call: DecodedJSONObject) throws -> Bool {
        guard case let .string(option)? = call["option"], let arguments = call["arguments"] else { return false }
        guard let schema = argumentSchemas[option] else { return true }
        return try NativeChatMCPInputSchema.accepts(arguments, branch: schema, root: input)
    }

    private static func argumentSchemas(
        _ arguments: DecodedJSONValue, names: Set<String>, input: DecodedJSONValue
    ) throws -> [String: DecodedJSONValue] {
        let shared = try NativeChatMCPInputSchema.dereference(arguments, root: input)
        guard let anyOf = shared["anyOf"] else {
            guard isObjectSchema(shared) else { throw invalid }
            return [:]
        }
        guard case let .array(branches) = anyOf else { throw invalid }
        var schemas: [String: DecodedJSONValue] = [:]
        for branch in branches {
            guard case let .object(fields) = branch, case let .string(title)? = fields["title"],
                  try isObjectSchema(NativeChatMCPInputSchema.dereference(branch, root: input))
            else { throw invalid }
            for name in title.components(separatedBy: " | ") {
                guard names.contains(name), schemas.updateValue(branch, forKey: name) == nil else { throw invalid }
            }
        }
        guard schemas.count == names.count else { throw invalid }
        return schemas
    }

    private static func isObjectSchema(_ fields: DecodedJSONObject) -> Bool {
        if case .string("object")? = fields["type"] { true } else { false }
    }

    private static func distinctStrings(_ value: DecodedJSONValue?) -> Set<String>? {
        guard case let .array(items)? = value else { return nil }
        var strings = Set<String>()
        for item in items {
            guard case let .string(string) = item, strings.insert(string).inserted else { return nil }
        }
        return strings
    }

    private static var invalid: NativeChatMCPToolBridge.Failure {
        .invalidCatalog
    }
}
