import Foundation
import VouchaAPI
import VouchaModels

typealias IntegrityPenaltyRow = ReportIntegrityPenalty

struct IntegrityPenaltyPage {
    let results: [IntegrityPenaltyRow]
    let pageInfo: Page<ReportIntegrityPenalty>.PageInfo
}

@MainActor
protocol IntegrityPenaltyServicing {
    func penalties(
        status: IntegrityPenaltyStatus?,
        after: String?,
        limit: Int
    ) async throws -> IntegrityPenaltyPage
    func penalty(id: String) async throws -> IntegrityPenaltyRow
    func revoke(id: String) async throws -> IntegrityPenaltyRow
}

struct APIIntegrityPenaltyService: IntegrityPenaltyServicing {
    let client: APIClient

    func penalties(
        status: IntegrityPenaltyStatus?,
        after: String?,
        limit: Int
    ) async throws -> IntegrityPenaltyPage {
        let response: ReportIntegrityPenaltiesResponse = try await client.send(
            .reportIntegrityPenalties(status: status, after: after, limit: limit)
        )
        return .init(results: response.results, pageInfo: response.pageInfo)
    }

    func penalty(id: String) async throws -> IntegrityPenaltyRow {
        let response: ReportIntegrityPenaltyEnvelope = try await client.send(.reportIntegrityPenalty(id: id))
        return response.penalty
    }

    func revoke(id: String) async throws -> IntegrityPenaltyRow {
        let response: ReportIntegrityPenaltyRevokeResponse = try await client.send(
            .revokeReportIntegrityPenalty(id: id)
        )
        return response.penalty
    }
}
