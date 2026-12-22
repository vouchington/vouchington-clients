import VouchaAPI
import VouchaModels

@MainActor
protocol IntegrityPenaltyReviewServicing: IntegrityPenaltyServicing {
    func reviewDue(after: String?, limit: Int) async throws -> IntegrityPenaltyPage
    func review(id: String) async throws -> IntegrityPenaltyRow
}

extension APIIntegrityPenaltyService: IntegrityPenaltyReviewServicing {
    func reviewDue(after: String?, limit: Int) async throws -> IntegrityPenaltyPage {
        let response: ReportIntegrityPenaltiesResponse = try await client.send(
            .reportIntegrityPenaltiesReviewDue(after: after, limit: limit)
        )
        return .init(results: response.results, pageInfo: response.pageInfo)
    }

    func review(id: String) async throws -> IntegrityPenaltyRow {
        let response: ReportIntegrityPenaltyEnvelope = try await client.send(
            .reviewReportIntegrityPenalty(id: id)
        )
        return response.penalty
    }
}
