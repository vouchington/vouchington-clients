import Observation
import ViewInspector
@testable import VouchaAPI
import VouchaAuth
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class StaffReportSignOutTests: NativeRouteSurfaceViewModelTestCase {
    private enum CleanupError: Error { case failed }

    func testFailedCleanupPermitsOnlyFreshStaffReadsForRetainedAccount() async throws {
        let client = try makeClient()
        let session = SessionManager(client: client)
        let account = "moderator"
        try session.synchronize(with: JSONDecoder.vouchaFixtureDecoder.decode(
            PrivateUser.self, from: PrivateUserTestFixture.userData(id: account, roles: ["moderator"])
        ))
        let model = ModerationReportsViewModel(client: client, viewerTier: .siteModerator, currentUserId: account)
        let other = ModerationReportsViewModel(client: client, viewerTier: .siteModerator, currentUserId: "other")
        let target = "00000000-0000-7000-8000-000000000911"
        let path = "/api/v1/copyright-notices/review-queue"
        let notes = "/api/v1/users/\(target)/mod-notes"
        let data = try ModerationReportsTestFixtures.staffFlat(ids: ["report"], systemIds: ["report"])
        model.staffReports = try JSONDecoder.vouchaFixtureDecoder.decode(
            StaffFlatModerationReportsResponse.self,
            from: Data(String(decoding: data, as: UTF8.self).replacingOccurrences(of: "user-2", with: target).utf8)
        ).reports
        model.mode = .flat
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("web.copyright.staff-queue.default"), 200)
        CannedFeedURLProtocol.handlers[notes] = (ApiFixtureLoader.data("native.moderation.mod-notes.default"), 200)
        let inspection = try ModerationReportsSurface(
            viewModel: model, isSignedIn: true, onNavigate: { _ in }, showSignIn: {}
        ).inspect()
        let copyright = try inspection.find(button: "Copyright matches")
        let moderatorNotes = try inspection.find(button: "View moderator notes")
        try copyright.tap()
        let previous = try XCTUnwrap(model.presentedRecords)
        await previous.load()
        XCTAssertFalse(previous.page.items.isEmpty)
        let dismissed = expectation(description: "old staff sheet dismissed")
        withObservationTracking {
            _ = model.presentedRecords
        } onChange: {
            dismissed.fulfill()
        }
        let started = expectation(description: "cleanup started")
        var gate: CheckedContinuation<Void, Never>?
        session.setBeforeSignOut { _ in
            await withCheckedContinuation { continuation in
                gate = continuation
                started.fulfill()
            }
            throw CleanupError.failed
        }
        let signingOut = Task { await session.signOut() }
        await fulfillment(of: [started, dismissed], timeout: 3)
        XCTAssertNil(model.presentedRecords)
        XCTAssertTrue(previous.page.items.isEmpty)
        model.showRecords(.copyright)
        XCTAssertNil(model.presentedRecords)
        gate?.resume()
        await signingOut.value

        XCTAssertEqual(session.currentUserId, account)
        XCTAssertNotNil(session.lastSignOutErrorMessage)
        other.showRecords(.copyright)
        XCTAssertNil(other.presentedRecords)
        await previous.load()
        XCTAssertTrue(previous.page.items.isEmpty)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)

        try moderatorNotes.tap()
        let freshNotes = try XCTUnwrap(model.presentedRecords)
        await freshNotes.load()
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(notes), 1)
        XCTAssertFalse(freshNotes.page.items.isEmpty)
        model.presentedRecords = nil
        try copyright.tap()
        let freshCopyright = try XCTUnwrap(model.presentedRecords)
        XCTAssertFalse(previous === freshCopyright)
        await freshCopyright.load()
        XCTAssertFalse(freshCopyright.page.items.isEmpty)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 2)
    }
}
