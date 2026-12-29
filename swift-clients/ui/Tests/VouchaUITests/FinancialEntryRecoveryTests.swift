import Foundation
import ViewInspector
import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import XCTest

@MainActor
final class FinancialEntryRecoveryTests: XCTestCase {
    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.reset()
    }

    override func tearDown() {
        CannedFeedURLProtocol.reset()
        super.tearDown()
    }

    func testLostSpendingResponseAndIntentionalDuplicate() async throws {
        let model = SpendingCategoriesViewModel(service: SpendingCategoryService(client: client()))
        var draft = SpendingCategoryDraft(locale: Locale(identifier: "en_US"))
        draft.updateAmountText("3")
        let path = "/api/v1/my/spending-categories"
        try await checkCreates(
            path: path,
            fixture: "native.spending-categories.create.default",
            retryList: model.load
        ) {
            _ = await model.create(spendingCategoryId: "topic", draft: draft)
        }
        let category = try XCTUnwrap(model.categories.first)
        CannedFeedURLProtocol.handlers["\(path)/\(category.id)"] = (Data(), 503)
        let failed = await model.delete(category)
        XCTAssertFalse(failed)
        XCTAssertNotNil(model.mutationErrorMessage)
        CannedFeedURLProtocol.handlers["\(path)/\(category.id)"] = (Data(), 404)
        let removed = await model.delete(category)
        XCTAssertTrue(removed)
        XCTAssertTrue(model.categories.isEmpty)
        XCTAssertNil(model.mutationErrorMessage)
    }

    func testChangedSpendingDraftAndReopeningReplaceFailedKey() async throws {
        let model = SpendingCategoriesViewModel(service: SpendingCategoryService(client: client()))
        var draft = SpendingCategoryDraft(locale: Locale(identifier: "en_US"))
        draft.updateAmountText("3")
        let path = "/api/v1/my/spending-categories"
        CannedFeedURLProtocol.errors[path] = URLError(.networkConnectionLost)
        _ = await model.create(spendingCategoryId: "topic", draft: draft)
        draft.note = "another entry"
        _ = await model.create(spendingCategoryId: "topic", draft: draft)
        CannedFeedURLProtocol.errors = [:]
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.spending-categories.empty"), 200)
        try await SpendingCategoriesSurface(viewModel: model).inspect().scrollView().callTask()
        CannedFeedURLProtocol.errors[path] = URLError(.networkConnectionLost)
        _ = await model.create(spendingCategoryId: "topic", draft: draft)
        XCTAssertEqual(try Set(keys()).count, 3)
    }

    func testLostCardResponseAndIntentionalDuplicate() async throws {
        let model = PaymentCardsViewModel(service: PaymentCardService(client: client()))
        let path = "/api/v1/my/cards"
        try await checkCreates(path: path, fixture: "native.cards.create.default", retryList: model.load) {
            await model.create(topicId: "topic")
        }
        let card = try XCTUnwrap(model.cards.first)
        CannedFeedURLProtocol.handlers["\(path)/\(card.id)"] = (Data(), 404)
        let removed = await model.delete(card)
        XCTAssertTrue(removed)
        XCTAssertTrue(model.cards.isEmpty)
    }

    func testLostStatusResponseAndIntentionalDuplicate() async throws {
        let model = RewardsProgramStatusesViewModel(service: RewardsProgramStatusService(client: client()))
        let path = "/api/v1/my/rewards-program-statuses"
        try await checkCreates(path: path, fixture: "native.rewards-statuses.create.default", retryList: model.load) {
            _ = await model.create(rewardsProgramStatusId: "topic")
        }
        let status = try XCTUnwrap(model.statuses.first)
        CannedFeedURLProtocol.handlers["\(path)/\(status.id)"] = (Data(), 503)
        let failed = await model.delete(status)
        XCTAssertFalse(failed)
        XCTAssertNotNil(model.mutationErrorMessage)
        CannedFeedURLProtocol.handlers["\(path)/\(status.id)"] = (Data(), 404)
        let removed = await model.delete(status)
        XCTAssertTrue(removed)
        XCTAssertTrue(model.statuses.isEmpty)
        XCTAssertNil(model.mutationErrorMessage)
    }

    func testPointValuationDeletionOnlyCommitsOnNotFoundOrSuccess() async throws {
        let model = PointValuationsViewModel(service: PointValuationService(client: client()))
        let path = "/api/v1/my/rewards-program-point-valuations"
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.point-valuations.page-1"), 200)
        await model.load()
        let original = try XCTUnwrap(model.valuations.first)
        let target = "\(path)/\(original.id)"
        CannedFeedURLProtocol.handlers[target] = (Data(), 503)
        let failed = await model.delete(original)
        XCTAssertFalse(failed)
        XCTAssertTrue(model.valuations.contains { $0.id == original.id })
        CannedFeedURLProtocol.handlers[target] = (Data(), 404)
        let removed = await model.delete(original)
        XCTAssertTrue(removed)
        XCTAssertFalse(model.valuations.contains { $0.id == original.id })
    }

    private func checkCreates(
        path: String,
        fixture: String,
        retryList: () async -> Void,
        add: () async -> Void
    ) async throws {
        CannedFeedURLProtocol.errors[path] = URLError(.networkConnectionLost)
        await add()
        await retryList()
        CannedFeedURLProtocol.errors = [:]
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data(fixture), 200)
        await add()
        let retry = try keys()
        XCTAssertEqual(retry.count, 2)
        XCTAssertEqual(retry.first, retry.last)
        await add()
        let intentional = try keys()
        XCTAssertEqual(intentional.count, 3)
        XCTAssertNotEqual(intentional.first, intentional.last)
    }

    private func keys() throws -> [UUID] {
        try CannedFeedURLProtocol.capturedRequests.filter { $0.method == "POST" }.map {
            try XCTUnwrap($0.idempotencyKey.flatMap(UUID.init(uuidString:)))
        }
    }

    private func client() -> APIClient {
        APIClient(
            config: AppConfig(baseURL: URL(string: "https://example.test")!, turnstileSiteKey: "test-site-key"),
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
    }
}
