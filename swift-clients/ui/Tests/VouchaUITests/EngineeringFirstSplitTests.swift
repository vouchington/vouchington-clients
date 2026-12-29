import Foundation
import SwiftUI
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class EngineeringFirstSplitTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/psql/jobs"
    private let locale = Locale(identifier: "en")

    func testFirstSplitConfirmsTheSelectedFamilyWithoutSendingDates() async throws {
        for family in FirstSplitFamily.allCases {
            let model = try makeModel(family)
            let view = NativeEngineeringPostgresqlRangeSection(viewModel: model)
            let count = CannedFeedURLProtocol.capturedMethods.count
            try view.inspect().find(button: UiMessages.string(.adminPostgresqlSplitFutureWrites, locale: locale)).tap()
            XCTAssertEqual(view.dialogMessage, "a, b")
            XCTAssertEqual(CannedFeedURLProtocol.capturedMethods.count, count)
            model.requestRangeConfirmation()
            await model.confirmRangeOperation()
            await model.confirmRangeOperation()
            XCTAssertEqual(CannedFeedURLProtocol.capturedMethods.count, count + 1)
            let body = try XCTUnwrap(CannedFeedURLProtocol.capturedBodies.last ?? nil)
            XCTAssertEqual(try JSONDecoder().decode([String: String].self, from: Data(body.utf8)), [
                "type": "createPartitions", "firstSplit": family.rawValue
            ])
            XCTAssertEqual(model.firstSplitStatus(family), .pending)
            XCTAssertNoThrow(try view.inspect().find(text: UiMessages.string(
                .nativeTaxonomyDataRequestProcessing,
                locale: locale
            )))
        }
    }

    func testRechecksAllPeersAtConfirmationAndCancelsOnRevocation() async throws {
        let model = try makeModel(.classifier)
        model.prepareFirstSplit(.classifier)
        model.partitions = try tables(.classifier, extra: ",\"first_split_pending\":true")
        await model.confirmRangeOperation()
        XCTAssertEqual(model.firstSplitStatus(.classifier), .pending)
        model.partitions = try tables(.classifier, extra: ",\"split_refusal\":\"validate_timeout\"")
        XCTAssertEqual(model.firstSplitStatus(.classifier), .refused)
        model.partitions = try tables(.classifier, rows: 9)
        XCTAssertEqual(model.firstSplitStatus(.classifier), .belowMinimum("b", 10))
        model.prepareFirstSplit(.classifier)
        XCTAssertNil(model.rangeConfirmation)
        model.partitions = try tables(.classifier)
        model.prepareFirstSplit(.classifier)
        model.updateRangeAccess(accountId: "account", isAdministrator: false)
        await model.confirmRangeOperation()
        XCTAssertTrue(CannedFeedURLProtocol.capturedMethods.isEmpty)
    }

    func testQueuedFamilySurvivesRefreshUntilTheWorkerReportsOrTheVisitEnds() async throws {
        let model = try makeModel(.classifier)
        CannedFeedURLProtocol.handlers["/api/v1/psql/migrations"] = (
            Data(#"{"applied":[],"pending":[],"total":0}"#.utf8), 200
        )
        let encoder = JSONEncoder()
        encoder.keyEncodingStrategy = .convertToSnakeCase
        func reload(extra: String = "") async throws {
            CannedFeedURLProtocol.handlers["/api/v1/psql/partitions"] = try (
                encoder.encode(tables(.classifier, extra: extra)), 200
            )
            await model.load()
            guard case .loaded = model.state else { return XCTFail("Expected successful refresh") }
        }
        model.prepareFirstSplit(.classifier)
        model.requestRangeConfirmation()
        await model.confirmRangeOperation()
        try await reload()
        XCTAssertEqual(model.firstSplitStatus(.classifier), .pending)
        model.prepareFirstSplit(.classifier)
        XCTAssertNil(model.rangeConfirmation)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
        try await reload(extra: #","first_split_pending":true"#)
        XCTAssertEqual(model.firstSplitStatus(.classifier), .pending)
        try await reload()
        XCTAssertEqual(model.firstSplitStatus(.classifier), .available)

        model.prepareFirstSplit(.classifier)
        model.requestRangeConfirmation()
        await model.confirmRangeOperation()
        try await reload(extra: #","split_refusal":"validate_timeout""#)
        XCTAssertEqual(model.firstSplitStatus(.classifier), .refused)
        try await reload()
        XCTAssertEqual(model.firstSplitStatus(.classifier), .available)

        model.prepareFirstSplit(.classifier)
        model.requestRangeConfirmation()
        await model.confirmRangeOperation()
        XCTAssertEqual(model.firstSplitStatus(.classifier), .pending)
        model.endPartitionVisit()
        XCTAssertEqual(model.firstSplitStatus(.classifier), .unavailable)
        try await reload()
        XCTAssertEqual(model.firstSplitStatus(.classifier), .available)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 3)
    }

    private func makeModel(_ family: FirstSplitFamily) throws -> NativeEngineeringPostgresqlViewModel {
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("web.admin.psql.jobs.default"), 200)
        let model = try NativeEngineeringPostgresqlViewModel(client: makeClient())
        model.updateRangeAccess(accountId: "account", isAdministrator: true)
        model.state = .loaded
        model.partitions = try tables(family)
        return model
    }

    private func tables(_ family: FirstSplitFamily, rows: Int = 10, extra: String = "") throws
        -> EngineeringPartitionStatusResponse {
        let tables = ["a", "b"].map { name in
            """
            {"name":"\(name)","partition_count":1,"total_size_bytes":8,"split_operator":"\(family.rawValue)",
             "estimated_rows":\(name == "a" ? 10 : rows),"minimum_split_rows":10,
             "partitions":[{"name":"child","size_bytes":8,"bound":"DEFAULT"}]\(name == "a" ? "" : extra)}
            """
        }.joined(separator: ",")
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        return try decoder.decode(EngineeringPartitionStatusResponse.self, from: Data("{\"tables\":[\(tables)]}".utf8))
    }
}
