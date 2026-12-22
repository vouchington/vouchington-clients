import VouchaLocalization
import VouchaModels

extension ImportExportViewModel {
    /// Outcome counts for a finished source import, or a topic import with refused rows.
    var resultSummaryText: UiVerbatimText? {
        if !route.isTopics {
            guard let summary = sourceSummary, summary.pendingRows == 0 || summary.completedAt != nil else {
                return nil
            }
            // The server counts relation-limit refusals inside failedRows.
            return Self.summaryText(
                completed: summary.completedRows,
                failed: summary.failedRows - summary.skippedRows,
                skipped: summary.skippedRows
            )
        }
        let refused = results.filter { $0.errorCode == .relationLimitReached }.count
        guard refused > 0 else { return nil }
        let failed = results.filter {
            ($0.status == .error || $0.status == .skipped) && $0.errorCode != .relationLimitReached
        }.count
        return Self.summaryText(completed: results.count - failed - refused, failed: failed, skipped: refused)
    }

    private static func summaryText(completed: Int, failed: Int, skipped: Int) -> UiVerbatimText {
        let result = UiVerbatimText.message(
            .sharedRelationLimitImportResult,
            numberParameters: [
                "completed": Double(completed),
                "failed": Double(failed),
                "skipped": Double(skipped)
            ]
        )
        guard skipped > 0 else { return result }
        return .composition(
            [result, .message(.sharedRelationLimitImportSkipped, numberParameters: ["count": Double(skipped)])],
            separator: " "
        )
    }
}
