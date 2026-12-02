import VouchaModels

public extension APIClient {
    func fetchModerationReport(reportId: String) async throws -> ModerationReportDetailResponse {
        try await send(.moderationReport(reportId: reportId))
    }
}
