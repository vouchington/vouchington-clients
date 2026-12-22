import Foundation
import VouchaAPI
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport

@MainActor
enum IntegrityPenaltyReviewTestSupport {
    static func dueRows(_ fixture: String = "review-due") throws -> IntegrityPenaltyPage {
        let response: ReportIntegrityPenaltiesResponse = try decode(
            "native.moderation.report-integrity.penalties.\(fixture)"
        )
        return .init(results: response.results, pageInfo: response.pageInfo)
    }

    static func reviewed() throws -> IntegrityPenaltyRow {
        let response: ReportIntegrityPenaltyEnvelope = try decode(
            "native.moderation.report-integrity.penalties.review"
        )
        return response.penalty
    }

    private static func decode<Value: Decodable>(_ id: String) throws -> Value {
        try JSONDecoder.vouchaFixtureDecoder.decode(Value.self, from: ApiFixtureLoader.data(id))
    }
}

@MainActor
final class IntegrityPenaltyReviewServiceDouble: IntegrityPenaltyReviewServicing {
    var duePages: [Result<IntegrityPenaltyPage, Error>] = []
    var reviewResults: [Result<IntegrityPenaltyRow, Error>] = []
    var exactResults: [Result<IntegrityPenaltyRow, Error>] = []
    var revokeResults: [Result<IntegrityPenaltyRow, Error>] = []
    var dueCalls: [(String?, Int)] = []
    var reviewCalls: [String] = []
    var exactCalls: [String] = []
    var revokeCalls: [String] = []

    func reviewDue(after: String?, limit: Int) async throws -> IntegrityPenaltyPage {
        dueCalls.append((after, limit))
        return try duePages.removeFirst().get()
    }

    func review(id: String) async throws -> IntegrityPenaltyRow {
        reviewCalls.append(id)
        return try reviewResults.removeFirst().get()
    }

    func penalty(id: String) async throws -> IntegrityPenaltyRow {
        exactCalls.append(id)
        return try exactResults.removeFirst().get()
    }

    func revoke(id: String) async throws -> IntegrityPenaltyRow {
        revokeCalls.append(id)
        return try revokeResults.removeFirst().get()
    }

    func penalties(
        status _: IntegrityPenaltyStatus?,
        after _: String?,
        limit _: Int
    ) async throws -> IntegrityPenaltyPage {
        fatalError("ledger listing is not used by the review queue")
    }
}
