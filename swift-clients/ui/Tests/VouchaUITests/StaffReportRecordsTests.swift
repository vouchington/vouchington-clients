import Observation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class StaffReportRecordsTests: NativeRouteSurfaceViewModelTestCase {
    private let userId = "00000000-0000-7000-8000-000000000911"
    private var notes: String {
        "/api/v1/users/\(userId)/mod-notes"
    }

    private let queue = "/api/v1/copyright-notices/review-queue"
    private let notesData = ApiFixtureLoader.data("native.moderation.mod-notes.default")
    private let queueData = ApiFixtureLoader.data("web.copyright.staff-queue.default")

    func testModeratorOpensUserNotesFromReportAndAdministratorOpensCopyrightQueue() async throws {
        let model = try ModerationReportsViewModel(client: makeClient(), viewerTier: .siteModerator)
        let data = try ModerationReportsTestFixtures.staffFlat(ids: ["report"], systemIds: ["report"])
        let reports = try JSONDecoder.vouchaFixtureDecoder.decode(
            StaffFlatModerationReportsResponse.self,
            from: replacing(data, "user-2", userId)
        )
        model.staffReports = reports.reports
        model.mode = .flat
        let inspection = try surface(model).inspect()
        try inspection.find(button: "View moderator notes").tap()
        let records = try XCTUnwrap(model.presentedRecords)
        XCTAssertEqual(records.source, .notes(userId: userId))
        CannedFeedURLProtocol.handlers[notes] = (notesData, 200)
        await records.load()
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.path, notes)
        XCTAssertEqual(query("limit"), "20")
        let sheet = try StaffReportRecordsSheet(records: records).inspect()
        for value in ["Moderator Notes", "moderator", "Deleted user", "Observed repeated spam.", "Fixture community"] {
            XCTAssertNoThrow(try sheet.find(text: value))
        }
        try sheet.find(button: "Done").tap()

        let admin = try ModerationReportsViewModel(client: makeClient(), viewerTier: .administrator)
        try surface(admin).inspect().find(button: "Copyright matches").tap()
        let copyright = try XCTUnwrap(admin.presentedRecords)
        XCTAssertEqual(copyright.source, .copyright)
        CannedFeedURLProtocol.handlers[queue] = (queueData, 200)
        await copyright.load()
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.path, queue)
        XCTAssertEqual(query("limit"), "20")
        let matches = try StaffReportRecordsSheet(records: copyright).inspect()
        XCTAssertNoThrow(try matches.find(text: "photo-author"))
        XCTAssertNoThrow(try matches.find(text: "Deleted user"))
        XCTAssertNoThrow(try matches.find(button: "Load more"))
    }

    func testMemberAndSignedOutCannotOpenStaffRecordsAndEpochChangeFencesOpening() throws {
        let client = try makeClient()
        let member = ModerationReportsViewModel(client: client, viewerTier: .member)
        XCTAssertThrowsError(try surface(member).inspect().find(button: "Copyright matches"))
        member.showRecords(.copyright)
        XCTAssertNil(member.presentedRecords)
        let admin = ModerationReportsViewModel(client: client, viewerTier: .administrator)
        XCTAssertThrowsError(try surface(admin, signedIn: false).inspect().find(button: "Copyright matches"))
        client.fenceSessionRequests()
        admin.showRecords(.copyright)
        XCTAssertNil(admin.presentedRecords)
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs.isEmpty)
    }

    func testStaffRecordsAcceptNullActorFlagsButRejectOmittedFlagsWithRetainedNames() async throws {
        for source in [StaffReportSource.notes(userId: userId), .copyright] {
            let model = try makeRecords(source)
            let path = source == .copyright ? queue : notes
            for value in [nil, NSNull()] {
                let data = try changingActorFlag(source, to: value)
                CannedFeedURLProtocol.handlers[path] = (data, 200)
                await model.load()
                if value == nil {
                    XCTAssertNotNil(model.page.lastError)
                    XCTAssertTrue(model.page.items.isEmpty)
                } else {
                    XCTAssertNil(model.page.lastError)
                    XCTAssertEqual(model.page.items.count, 2)
                    XCTAssertNil(model.page.items.first?.deleted)
                }
            }
        }
    }

    private func changingActorFlag(_ source: StaffReportSource, to value: NSNull?) throws -> Data {
        switch source {
        case .notes:
            var root = try object(notesData)
            var rows = try XCTUnwrap(root["notes"] as? [[String: Any]])
            rows[0]["author_is_deleted"] = value
            root["notes"] = rows
            return try JSONSerialization.data(withJSONObject: root)
        case .copyright:
            var root = try object(queueData)
            var cases = try XCTUnwrap(root["copyright_notices"] as? [[String: Any]])
            var matches = try XCTUnwrap(cases[1]["staydown_matches"] as? [[String: Any]])
            matches[0]["uploaded_by_is_deleted"] = value
            cases[1]["staydown_matches"] = matches
            root["copyright_notices"] = cases
            return try JSONSerialization.data(withJSONObject: root)
        }
    }

    func testNotesReadLastIdIgnoreDeletedNoteBodiesAndDistinguishUnnamedFromDeleted() async throws {
        let model = try makeRecords(.notes(userId: userId))
        var root = try object(notesData)
        var rows = try XCTUnwrap(root["notes"] as? [[String: Any]])
        rows[0]["author_username"] = NSNull()
        rows[1]["author_display_name"] = "Former moderator"
        var hidden = rows[1]
        hidden["deleted_at"] = hidden["created_at"]
        hidden["id"] = "00000000-0000-7000-8000-000000000123"
        hidden["body"] = "Removed body"
        root["notes"] = rows + [hidden]
        root["page_info"] = ["has_next_page": true]
        CannedFeedURLProtocol.handlers[notes] = try (JSONSerialization.data(withJSONObject: root), 200)
        await model.load()
        let sheet = try StaffReportRecordsSheet(records: model).inspect()
        XCTAssertNoThrow(try sheet.find(text: "Unnamed user"))
        XCTAssertNoThrow(try sheet.find(text: "Deleted user"))
        XCTAssertThrowsError(try sheet.find(text: "Former moderator"))
        XCTAssertThrowsError(try sheet.find(text: "Removed body"))
        CannedFeedURLProtocol.handlers[notes] = (notesData, 200)
        await model.load()
        XCTAssertEqual(query("after"), hidden["id"] as? String)
        XCTAssertEqual(model.page.items.count, 2)
        XCTAssertFalse(model.page.hasMore)
    }

    func testCopyrightRedactsContactAndUnnamedUploaderAndUsesOpaqueCursorAfterFailure() async throws {
        let model = try makeRecords(.copyright)
        var root = try object(queueData)
        var cases = try XCTUnwrap(root["copyright_notices"] as? [[String: Any]])
        var matches = try XCTUnwrap(cases[1]["staydown_matches"] as? [[String: Any]])
        matches[0]["uploaded_by_username"] = NSNull()
        matches[1]["uploaded_by_username"] = "Removed uploader"
        cases[1]["id"] = "notice-one"
        matches[0]["image_id"] = "first-image"
        var second = matches[0]
        second["id"] = "another-match"
        second["image_id"] = "second-image"
        matches.append(second)
        cases[1]["staydown_matches"] = matches
        cases[1]["staydown_matches_has_more"] = true
        cases[1]["claimant"] = ["contact": "private@example.test"]
        root["copyright_notices"] = cases
        CannedFeedURLProtocol.handlers[queue] = try (JSONSerialization.data(withJSONObject: root), 200)
        await model.load()
        let sheet = StaffReportRecordsSheet(records: model)
        let loaded = try sheet.inspect()
        XCTAssertNoThrow(try loaded.find(text: "Only some matches are shown."))
        XCTAssertNoThrow(try loaded.find(text: "Unnamed user"))
        XCTAssertNoThrow(try loaded.find(text: "Deleted user"))
        XCTAssertNoThrow(try loaded.find(text: "Case notice-one"))
        XCTAssertNoThrow(try loaded.find(text: "Image ID"))
        XCTAssertNoThrow(try loaded.find(text: "first-image"))
        XCTAssertNoThrow(try loaded.find(text: "second-image"))
        XCTAssertThrowsError(try loaded.find(text: "Removed uploader"))
        XCTAssertThrowsError(try loaded.find(text: "private@example.test"))
        CannedFeedURLProtocol.handlers[queue] = (Data(#"{"message":"raw staff error"}"#.utf8), 500)
        try await tapAndWait("Load more", in: sheet)
        XCTAssertEqual(query("after"), "copyright-staff-next")
        XCTAssertNoThrow(try sheet.inspect().find(text: "Unable to load"))
        XCTAssertThrowsError(try sheet.inspect().find(text: "raw staff error"))
        XCTAssertNoThrow(try sheet.inspect().find(button: "Try again"))
        XCTAssertEqual(model.page.items.count, 3)
        CannedFeedURLProtocol.handlers[queue] = (emptyQueue, 200)
        try await tapAndWait("Try again", in: sheet)
        XCTAssertEqual(query("after"), "copyright-staff-next")
        XCTAssertFalse(model.page.hasMore)
        XCTAssertNil(model.page.lastError)
        XCTAssertEqual(model.page.items.count, 3)
    }

    func testRequestFenceDismissesVisibleRecordsBeforeSignOutCleanupCompletes() async throws {
        let client = try makeClient()
        let reports = ModerationReportsViewModel(client: client, viewerTier: .siteModerator)
        reports.showRecords(.copyright)
        let records = try XCTUnwrap(reports.presentedRecords)
        CannedFeedURLProtocol.handlers[queue] = (queueData, 200)
        await records.load()
        XCTAssertNoThrow(try StaffReportRecordsSheet(records: records).inspect().find(text: "photo-author"))
        let dismissed = expectation(description: "sheet dismissed without another read")
        withObservationTracking {
            _ = reports.presentedRecords
        } onChange: {
            dismissed.fulfill()
        }

        client.fenceSessionRequests()

        await fulfillment(of: [dismissed], timeout: 3)
        XCTAssertNil(reports.presentedRecords)
        XCTAssertTrue(records.page.items.isEmpty)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(queue), 1)
    }

    func testAccessLossOnContinuationRemovesVisibleRecordsAndStopsReading() async throws {
        let model = try makeRecords(.copyright)
        CannedFeedURLProtocol.handlers[queue] = (queueData, 200)
        await model.load()
        XCTAssertEqual(model.page.items.count, 2)
        CannedFeedURLProtocol.handlers[queue] = (Data(#"{"message":"private error"}"#.utf8), 403)
        await model.load()
        XCTAssertFalse(model.canRead)
        let sheet = try StaffReportRecordsSheet(records: model).inspect()
        XCTAssertNoThrow(try sheet.find(text: "Staff access required"))
        XCTAssertThrowsError(try sheet.find(text: "private error"))
        XCTAssertThrowsError(try sheet.find(text: "photo-author"))
        XCTAssertThrowsError(try sheet.find(button: "Try again"))
        await model.load()
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(queue), 2)
        XCTAssertTrue(model.page.items.isEmpty)
    }

    func testLateResponsesAfterDismissalOrAccountFenceNeverPublishAndLoadsAreSerialized() async throws {
        for fence in [true, false] {
            let client = try makeClient()
            let model = StaffReportRecords(source: .copyright, client: client, epoch: client.sessionEpoch)
            CannedFeedURLProtocol.handlers[queue] = (queueData, 200)
            CannedFeedURLProtocol.suspendResponse(path: queue)
            let task = Task { await model.load() }
            let held = await CannedFeedURLProtocol.waitForSuspendedResponse(path: queue)
            XCTAssertTrue(held)
            await model.load()
            if fence {
                client.fenceSessionRequests()
            } else {
                model.invalidate()
            }
            CannedFeedURLProtocol.releaseResponse(path: queue)
            await task.value
            XCTAssertTrue(model.page.items.isEmpty)
            XCTAssertFalse(model.canRead)
        }
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(queue), 2)
    }

    func testMismatchedNotesFailClosedAndEmptyListsShowRecovery() async throws {
        let model = try makeRecords(.notes(userId: userId))
        CannedFeedURLProtocol.handlers[notes] = (replacing(notesData, userId, "unrelated"), 200)
        await model.load()
        XCTAssertTrue(model.page.items.isEmpty)
        XCTAssertNotNil(model.page.lastError)
        let empty = Data(#"{"notes":[],"page_info":{"has_next_page":false}}"#.utf8)
        CannedFeedURLProtocol.handlers[notes] = (empty, 200)
        await model.load()
        let notesSheet = try StaffReportRecordsSheet(records: model).inspect()
        XCTAssertNoThrow(try notesSheet.find(text: "No moderator notes on this page."))
        let copyright = try makeRecords(.copyright)
        CannedFeedURLProtocol.handlers[queue] = (emptyQueue, 200)
        await copyright.load()
        let copyrightSheet = try StaffReportRecordsSheet(records: copyright).inspect()
        XCTAssertNoThrow(try copyrightSheet.find(text: "No matches on this page."))
    }

    func testEmptyQueuePageCanContinueAndRejectsRepeatedCursor() async throws {
        let model = try makeRecords(.copyright)
        let empty = Data(#"{"copyright_notices":[],"page_info":{"has_next_page":true,"end_cursor":"opaque"}}"#.utf8)
        CannedFeedURLProtocol.handlers[queue] = (empty, 200)
        await model.load()
        let sheet = StaffReportRecordsSheet(records: model)
        XCTAssertNoThrow(try sheet.inspect().find(button: "Load more"))
        await model.load()
        XCTAssertEqual(query("after"), "opaque")
        XCTAssertNotNil(model.page.lastError)
        XCTAssertTrue(model.page.items.isEmpty)
    }

    private func tapAndWait(_ title: String, in sheet: StaffReportRecordsSheet) async throws {
        CannedFeedURLProtocol.suspendResponse(path: queue)
        try sheet.inspect().find(button: title).tap()
        let held = await CannedFeedURLProtocol.waitForSuspendedResponse(path: queue)
        XCTAssertTrue(held)
        let finished = expectation(description: title)
        withObservationTracking {
            _ = sheet.records.page
        } onChange: {
            finished.fulfill()
        }
        CannedFeedURLProtocol.releaseResponse(path: queue)
        await fulfillment(of: [finished], timeout: 5)
        XCTAssertFalse(sheet.records.page.isLoading)
    }

    private var emptyQueue: Data {
        Data(#"{"copyright_notices":[],"page_info":{"has_next_page":false}}"#.utf8)
    }

    private func makeRecords(_ source: StaffReportSource) throws -> StaffReportRecords {
        let client = try makeClient()
        return StaffReportRecords(source: source, client: client, epoch: client.sessionEpoch)
    }

    private func query(_ name: String) -> String? {
        CannedFeedURLProtocol.capturedURLs.last.flatMap {
            URLComponents(url: $0, resolvingAgainstBaseURL: false)?.queryItems?.first { $0.name == name }?.value
        }
    }

    private func replacing(_ data: Data, _ old: String, _ new: String) -> Data {
        Data(String(decoding: data, as: UTF8.self).replacingOccurrences(of: old, with: new).utf8)
    }

    private func object(_ data: Data) throws -> [String: Any] {
        try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    private func surface(_ model: ModerationReportsViewModel, signedIn: Bool = true) -> ModerationReportsSurface {
        ModerationReportsSurface(viewModel: model, isSignedIn: signedIn, onNavigate: { _ in }, showSignIn: {})
    }
}
