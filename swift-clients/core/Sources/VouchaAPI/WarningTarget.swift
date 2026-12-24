import Foundation

/// Who a warning is for. A request names a person or a report, never both.
public enum WarningTarget: Equatable, Sendable {
    case user(String)
    case report(String)

    /// The target typed into a form with a field for each id: nil unless exactly one is filled in.
    public init?(userId: String, reportId: String) {
        let userId = userId.trimmingCharacters(in: .whitespacesAndNewlines)
        let reportId = reportId.trimmingCharacters(in: .whitespacesAndNewlines)
        switch (userId.isEmpty, reportId.isEmpty) {
        case (false, true): self = .user(userId)
        case (true, false): self = .report(reportId)
        default: return nil
        }
    }

    var userId: String? {
        guard case let .user(id) = self else { return nil }
        return id
    }

    var reportId: String? {
        guard case let .report(id) = self else { return nil }
        return id
    }
}
