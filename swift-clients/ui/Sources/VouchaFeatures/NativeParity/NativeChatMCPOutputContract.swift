import VouchaAPI
import VouchaModels

struct NativeChatMCPOutputContract {
    let root: DecodedJSONValue
    private let options: DecodedJSONObject?
    private let rootOptions: Set<String>
    private let rootAnyOfOptions: [String: Int]

    init(fields: DecodedJSONObject) throws {
        guard let schema = fields["outputSchema"] else { throw NativeChatMCPToolBridge.Failure.invalidCatalog }
        try NativeChatMCPInputSchema.validateSchema(schema, output: true)
        root = schema
        rootAnyOfOptions = Self.rootAnyOfIndices(fields)
        rootOptions = Self.rootPointerOptions(fields)
        if let meta = fields["_meta"], case .object = meta {} else if fields["_meta"] != nil {
            throw NativeChatMCPToolBridge.Failure.invalidCatalog
        }
        let names = try NativeChatMCPOptionEnvelope.read(fields["inputSchema"])?.names
        guard case let .object(meta)? = fields["_meta"], let pointers = meta["voucha/optionOutputPointers"] else {
            guard names == nil else { throw NativeChatMCPToolBridge.Failure.invalidCatalog }
            options = nil
            return
        }
        guard case let .object(mapping) = pointers, !mapping.hasCanonicallyEquivalentMemberNames,
              let names, names == Set(mapping.keys) else {
            throw NativeChatMCPToolBridge.Failure.invalidCatalog
        }
        options = try DecodedJSONObject(members: mapping.map { key, pointer in
            guard case let .string(path) = pointer else { throw NativeChatMCPToolBridge.Failure.invalidCatalog }
            return try (key, Self.resolve(path, root: schema))
        })
    }

    func validate(_ result: MemberMCPClient.ToolResult, arguments: DecodedJSONObject) throws {
        guard result.isError != true else { return }
        var selected: DecodedJSONValue?
        var selectedIndex: Int?
        if let options {
            guard case let .string(option)? = arguments["option"], let schema = options[option] else {
                throw NativeChatMCPToolBridge.Failure.invalidOutput
            }
            selected = rootOptions.contains(option) ? nil : schema
            selectedIndex = rootAnyOfOptions[option]
        }
        guard let value = result.structuredContent else { throw NativeChatMCPToolBridge.Failure.invalidOutput }
        do {
            guard try NativeChatMCPInputSchema.acceptsOutput(
                value, schema: root, root: root, selectedSchema: selected, selectedRootAnyOfIndex: selectedIndex
            ) else {
                throw NativeChatMCPToolBridge.Failure.invalidOutput
            }
        } catch NativeChatMCPInputSchema.Failure.unsupportedSchema {
            // The catalog schema was validated when this contract was created. An
            // unsupportedSchema error here means output validation could not safely complete.
            throw NativeChatMCPToolBridge.Failure.invalidOutput
        }
    }

    private static func pointerMapping(_ fields: DecodedJSONObject) -> DecodedJSONObject {
        guard case let .object(meta)? = fields["_meta"],
              case let .object(mapping)? = meta["voucha/optionOutputPointers"] else { return [:] }
        return mapping
    }

    private static func rootAnyOfIndices(_ fields: DecodedJSONObject) -> [String: Int] {
        pointerMapping(fields).reduce(into: [:]) { indices, entry in
            if case let .string(path) = entry.1, path.hasPrefix("#/anyOf/"),
               let index = Int(path.dropFirst("#/anyOf/".count)) { indices[entry.0] = index }
        }
    }

    private static func rootPointerOptions(_ fields: DecodedJSONObject) -> Set<String> {
        Set(pointerMapping(fields).compactMap { key, value in
            if case .string("#") = value { key } else { nil }
        })
    }

    private static func resolve(_ path: String, root: DecodedJSONValue) throws -> DecodedJSONValue {
        if path == "#" { return root }
        let parts = path.split(separator: "/", omittingEmptySubsequences: false)
        guard parts.count == 3, parts[0] == "#", parts[1] == "anyOf", let index = Int(parts[2]),
              index >= 0, String(index) == parts[2], case let .object(fields) = root,
              case let .array(branches)? = fields["anyOf"], branches.indices.contains(index) else {
            throw NativeChatMCPToolBridge.Failure.invalidCatalog
        }
        return branches[index]
    }
}
