/// A save the server refused: what the person asked for and the stored value now shown beside it.
public struct DynamicConfigFieldConflict: Sendable, Equatable {
    public let requested: DynamicConfigValue
    public var current: DynamicConfigValue
    /// The other settings the refusal named. A refresh drops them with the message that listed them.
    public var related: [DynamicConfigSetting]

    public init(
        requested: DynamicConfigValue,
        current: DynamicConfigValue,
        related: [DynamicConfigSetting] = []
    ) {
        self.requested = requested
        self.current = current
        self.related = related
    }
}

/// Editor drafts, the loaded value behind each one, and unresolved conflicts.
public struct DynamicConfigDraftState: Sendable {
    public var drafts: [String: String] = [:]
    public private(set) var conflicts: [String: DynamicConfigFieldConflict] = [:]
    private var loaded: [String: DynamicConfigValue] = [:]

    public init() {}

    /// The value a save compares against: the conflict's current value when one is shown,
    /// otherwise the value the editor started from.
    public func expected(for field: DynamicConfigField) -> DynamicConfigValue {
        conflicts[field.name]?.current ?? loaded[field.name] ?? field.value
    }

    public mutating func recordConflict(field: String, _ conflict: DynamicConfigFieldConflict) {
        conflicts[field] = conflict
    }

    /// Replaces the drafts with a loaded namespace. Refreshing the same namespace keeps the
    /// conflicted drafts and replaces their current values with the ones just loaded.
    public mutating func load(_ namespace: DynamicConfigNamespace, isRefresh: Bool) {
        let kept = isRefresh ? conflicts : [:]
        let keptDrafts = drafts
        drafts = [:]
        loaded = [:]
        conflicts = [:]
        for field in namespace.fields {
            seed(field)
            guard var conflict = kept[field.name] else { continue }
            conflict.current = field.value
            conflict.related = []
            conflicts[field.name] = conflict
            drafts[field.name] = keptDrafts[field.name]
        }
    }

    /// Applies the namespace returned after a save, keeping unsaved edits and refused drafts of other fields.
    public mutating func applySaved(_ namespace: DynamicConfigNamespace, field savedField: String) {
        conflicts[savedField] = nil
        let previousDrafts = drafts
        let previousLoaded = loaded
        drafts = [:]
        loaded = [:]
        for field in namespace.fields {
            seed(field)
            guard field.name != savedField, field.type != .boolean,
                  let draft = previousDrafts[field.name],
                  let start = previousLoaded[field.name],
                  draft != start.editableValue || conflicts[field.name] != nil
            else { continue }
            drafts[field.name] = draft
            loaded[field.name] = start
        }
    }

    private mutating func seed(_ field: DynamicConfigField) {
        loaded[field.name] = field.value
        if field.type != .boolean {
            drafts[field.name] = field.value.editableValue
        }
    }
}
