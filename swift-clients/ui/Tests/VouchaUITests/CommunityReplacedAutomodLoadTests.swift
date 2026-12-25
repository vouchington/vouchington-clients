import Foundation
@testable import VouchaFeatures
import XCTest

extension CommunityViewModelTests {
    func testALateAutomodFailureLeavesANewerLoad() async throws {
        let actionsPath = "/api/v1/communities/builders/automod/recent-actions"
        registerDetailFixtures()
        CannedFeedURLProtocol.handlers[actionsPath] = (Data("{}".utf8), 403)
        CannedFeedURLProtocol.suspendResponse(path: actionsPath)
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders")

        let first = Task { await viewModel.loadCommunityAutomodRecentActions() }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: actionsPath)
        XCTAssertTrue(suspended)
        await viewModel.load()
        CannedFeedURLProtocol.releaseResponse(path: actionsPath)
        await first.value

        XCTAssertEqual(viewModel.state, .loaded)
    }

    func testAnOlderAutomodFailureLeavesTheNewerReadLoading() async throws {
        let actionsPath = "/api/v1/communities/builders/automod/recent-actions"
        CannedFeedURLProtocol.handlers[actionsPath] = (Data("{}".utf8), 403)
        CannedFeedURLProtocol.suspendResponse(path: actionsPath)
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders")

        let older = Task { await viewModel.loadCommunityAutomodRecentActions() }
        let first = await CannedFeedURLProtocol.waitForSuspendedResponse(path: actionsPath)
        XCTAssertTrue(first)
        let newer = Task { await viewModel.loadCommunityAutomodRecentActions() }
        let second = await CannedFeedURLProtocol.waitForSuspendedResponse(path: actionsPath, minimumCount: 2)
        XCTAssertTrue(second)
        CannedFeedURLProtocol.releaseOldestResponse(path: actionsPath)
        await older.value

        XCTAssertEqual(viewModel.state, .loading)
        CannedFeedURLProtocol.releaseResponse(path: actionsPath)
        await newer.value
    }
}
