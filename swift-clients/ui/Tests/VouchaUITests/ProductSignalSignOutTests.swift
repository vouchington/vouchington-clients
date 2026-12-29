import AVFoundation
import Foundation
import VouchaAPI
import VouchaAuth
import VouchaCore
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class ProductSignalSignOutTests: NativeRouteSurfaceViewModelTestCase {
    private enum CleanupFailure: Error { case failed }
    private let page = "00000000-0000-7000-8000-000000000001"
    private let item = "00000000-0000-7000-8000-000000000002"
    private let path = "/api/v1/events"

    func testFirstPlayFromBeforeFailedSignOutIsDiscarded() async throws {
        let client = try makeClient()
        let session = SessionManager(client: client)
        session.setBeforeSignOut { _ in throw CleanupFailure.failed }
        _ = try signedInModel(session, client: client)
        let controller = PodcastPlaybackController(client: client, sessionManager: session)
        let source = AVPlayerItem(url: URL(fileURLWithPath: "/buffering.mp3"))
        controller.player.replaceCurrentItem(with: source)
        controller.observeFirstPlay(source, episode: item)
        let stale = try XCTUnwrap(controller.firstPlayQueue)
        await session.signOut()
        XCTAssertNotNil(session.lastSignOutErrorMessage)
        XCTAssertTrue(session.isSignedIn)
        controller.playbackChanged(.playing, source: source, episode: item, queue: stale)
        await stale.productSignalTask?.value
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 0)
        controller.observeFirstPlay(source, episode: item)
        let current = try XCTUnwrap(controller.firstPlayQueue)
        controller.playbackChanged(.playing, source: source, episode: item, queue: current)
        await current.productSignalTask?.value
        XCTAssertEqual(try singleBatch().map { $0["target_id"] }, [item])
    }

    func testOldItemLoadCannotReportAnOpenAfterFailedSignOut() async throws {
        let client = try makeClient()
        let session = SessionManager(client: client)
        session.setBeforeSignOut { _ in throw CleanupFailure.failed }
        try session.synchronize(with: user("member-a"))
        let id = "00000000-0000-7000-8000-000000007886"
        let itemPath = "/api/v1/rss-feed-items/\(id)"
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/news"))
        let model = NativeRouteSurfaceViewModel(
            entry: route.entry, client: client, routeMatch: route.match, routeQuery: "rss_item=\(id)",
            isSignedIn: true, currentUserId: session.currentUserId
        )
        CannedFeedURLProtocol.handlers[itemPath] = (ApiFixtureLoader.data("native.rss-feed-item.detail.default"), 200)
        CannedFeedURLProtocol.suspendResponse(path: itemPath)
        defer { CannedFeedURLProtocol.releaseResponse(path: itemPath) }
        let loading = Task { await model.load() }
        let parked = await CannedFeedURLProtocol.waitForSuspendedResponse(path: itemPath)
        XCTAssertTrue(parked)
        await session.signOut()
        XCTAssertNotNil(session.lastSignOutErrorMessage)
        CannedFeedURLProtocol.releaseResponse(path: itemPath)
        await loading.value
        await settleProductSignals(model)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 0)
    }

    func testGrantFailureDropsOldBatchAndAdmitsOneNewClick() async throws {
        let client = try makeClient()
        let session = SessionManager(client: client)
        session.setBeforeSignOut { _ in throw CleanupFailure.failed }
        let model = try signedInModel(session, client: client)
        model.recordPublicLandingItemClick(landingPageId: page, itemId: page)
        await session.signOut()
        XCTAssertEqual(session.currentUserId, "member-a")
        XCTAssertNotNil(session.lastSignOutErrorMessage)
        model.recordPublicLandingItemClick(landingPageId: page, itemId: item)
        await settleProductSignals(model)
        let events = try singleBatch()
        XCTAssertEqual(events.map { $0["target_id"] }, [item])
    }

    func testFencedInFlightBatchCannotConsumeOrReplayNewActivity() async throws {
        let client = try makeClient()
        let session = SessionManager(client: client)
        session.setBeforeSignOut { _ in throw CleanupFailure.failed }
        let model = try signedInModel(session, client: client)
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        model.recordPublicLandingItemClick(landingPageId: page, itemId: page)
        let parked = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(parked)
        let oldTask = try XCTUnwrap(model.productQueue.productSignalTask)
        model.recordPublicLandingItemClick(landingPageId: page, itemId: page)
        await session.signOut()
        model.recordPublicLandingItemClick(landingPageId: page, itemId: item)
        CannedFeedURLProtocol.releaseResponse(path: path)
        await oldTask.value
        await settleProductSignals(model)
        let requests = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == path }
        XCTAssertEqual(requests.count, 2)
        XCTAssertEqual(try events(requests.first?.body).map { $0["target_id"] }, [page])
        XCTAssertEqual(try events(requests.last?.body).map { $0["target_id"] }, [item])
    }

    func testCookieFailureAllowsAnotherActivationOnTheSameScreen() async throws {
        let client = try makeClient()
        let session = SessionManager(client: client, beforeClearSessionCookies: { throw CleanupFailure.failed })
        let model = try signedInModel(session, client: client)
        model.beginProductSurfaceActivation()
        model.recordRssFeedView(feedId: item)
        model.endProductSurfaceActivation()
        await session.signOut()
        XCTAssertEqual(session.currentUserId, "member-a")
        XCTAssertNotNil(session.lastSignOutErrorMessage)
        model.beginProductSurfaceActivation()
        model.recordRssFeedView(feedId: item)
        model.recordRssFeedView(feedId: item)
        await settleProductSignals(model)
        XCTAssertEqual(try singleBatch(), [["type": "page_view", "page_id": item, "page_kind": "rss_feed"]])
    }

    func testAuthenticatedReplacementRejectsClicksFromThePreviousMember() async throws {
        let client = try makeClient()
        let session = SessionManager(client: client)
        let oldScreen = try signedInModel(session, client: client)
        let login = "/api/v1/auth/email-address/login"
        CannedFeedURLProtocol.handlers[login] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.setResponseHeaders(["Set-Cookie": "st=replacement; Path=/; HttpOnly"], path: login)
        let _: VouchaAuth.EmptyResponse = try await client.send(.verifyEmailOTP(
            email: "test@example.org",
            code: "ABCDEFGH23"
        ))
        try session.synchronize(with: user("member-b"))
        oldScreen.recordPublicLandingItemClick(landingPageId: page, itemId: page)
        await settleProductSignals(oldScreen)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 0)
        let current = try NativeRouteSurfaceViewModel(
            entry: entry(for: .landingPages), client: client, isSignedIn: true, currentUserId: session.currentUserId
        )
        current.recordPublicLandingItemClick(landingPageId: page, itemId: item)
        await settleProductSignals(current)
        XCTAssertEqual(try singleBatch().map { $0["target_id"] }, [item])
    }

    func testSuccessfulSignOutAndReplacementNeverAdmitOldScreenClicks() async throws {
        let client = try makeClient()
        let session = SessionManager(client: client)
        let model = try signedInModel(session, client: client)
        CannedFeedURLProtocol.handlers["/api/v1/auth/logout"] = (Data("{}".utf8), 200)
        model.recordPublicLandingItemClick(landingPageId: page, itemId: page)
        await session.signOut()
        XCTAssertFalse(session.isSignedIn)
        model.recordPublicLandingItemClick(landingPageId: page, itemId: page)
        try session.synchronize(with: user("member-b"))
        model.recordPublicLandingItemClick(landingPageId: page, itemId: page)
        await settleProductSignals(model)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 0)
    }

    private func user(_ id: String) throws -> PrivateUser {
        try JSONDecoder.vouchaFixtureDecoder.decode(PrivateUser.self, from: PrivateUserTestFixture.userData(id: id))
    }

    private func signedInModel(_ session: SessionManager, client: APIClient) throws -> NativeRouteSurfaceViewModel {
        try session.synchronize(with: user("member-a"))
        CannedFeedURLProtocol.handlers[path] = (Data(#"{"accepted":1,"rejected":0}"#.utf8), 200)
        return try NativeRouteSurfaceViewModel(
            entry: entry(for: .landingPages), client: client, isSignedIn: true, currentUserId: session.currentUserId
        )
    }

    private func singleBatch() throws -> [[String: String]] {
        let requests = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == path }
        XCTAssertEqual(requests.count, 1)
        return try events(requests.first?.body)
    }

    private func events(_ rawBody: String?) throws -> [[String: String]] {
        let body = try XCTUnwrap(rawBody)
        let batch = try JSONDecoder().decode([String: [[String: String]]].self, from: Data(body.utf8))
        return try XCTUnwrap(batch["events"])
    }
}
