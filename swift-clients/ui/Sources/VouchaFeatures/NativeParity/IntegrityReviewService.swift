import VouchaAPI
import VouchaModels

enum IntegrityStatusFilter: String, CaseIterable {
    case pending, resolved, all

    var apiStatus: IntegrityFlagStatus? {
        switch self {
        case .pending: .pending
        case .resolved: .resolved
        case .all: nil
        }
    }

}

@MainActor
protocol ReportIntegrityServicing {
    func flags(
        status: IntegrityFlagStatus?,
        after: String?,
        limit: Int
    ) async throws -> ReportIntegrityFlagsResponse
    func flag(id: String) async throws -> ReportIntegrityFlag
    func dismiss(flagId: String) async throws -> ReportIntegrityFlag
    func penalizeReporters(flagId: String) async throws -> ReportIntegrityPenaltyResponse
}

struct APIReportIntegrityService: ReportIntegrityServicing {
    let client: APIClient

    func flags(
        status: IntegrityFlagStatus?,
        after: String?,
        limit: Int
    ) async throws -> ReportIntegrityFlagsResponse {
        try await client.send(.reportIntegrityFlags(status: status, after: after, limit: limit))
    }

    func flag(id: String) async throws -> ReportIntegrityFlag {
        let response: ReportIntegrityFlagEnvelope = try await client.send(.reportIntegrityFlag(id: id))
        return response.flag
    }

    func dismiss(flagId: String) async throws -> ReportIntegrityFlag {
        let response: ReportIntegrityFlagEnvelope = try await client.send(
            .dismissReportIntegrityFlag(id: flagId)
        )
        return response.flag
    }

    func penalizeReporters(flagId: String) async throws -> ReportIntegrityPenaltyResponse {
        try await client.send(.applyReportIntegrityPenalty(flagId: flagId))
    }
}
