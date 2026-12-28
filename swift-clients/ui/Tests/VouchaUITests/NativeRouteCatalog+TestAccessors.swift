import VouchaFeatures

extension NativeRouteCatalogEntry {
    var exclusionAuditMetadata: NativeRouteExclusionAuditMetadata? {
        guard case let .excluded(metadata) = kind else { return nil }
        return metadata
    }
}

extension NativeRouteCatalog {
    static var includedEntries: [NativeRouteCatalogEntry] {
        entries.filter {
            if case .included = $0.kind {
                true
            } else {
                false
            }
        }
    }

    static var excludedEntries: [NativeRouteCatalogEntry] {
        entries.filter {
            if case .excluded = $0.kind {
                true
            } else {
                false
            }
        }
    }
}

extension NativeRouteParityChecker {
    func destinationIdentifier(for webPath: String) -> NativeRouteDestinationIdentifier? {
        guard case let .included(destination, _, _) = resolution(for: webPath) else {
            return nil
        }
        return destination
    }
}
