enum IntegrityRouteKind: String, CaseIterable {
    case reportFlags = "/report-integrity/flags"
    case reportPenalties = "/report-integrity/penalties"

    init?(path: String?) {
        guard let path else { return nil }
        self.init(rawValue: path)
    }
}
