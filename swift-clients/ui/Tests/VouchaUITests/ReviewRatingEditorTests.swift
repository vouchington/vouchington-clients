import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class ReviewRatingEditorTests: NativeRouteSurfaceViewModelTestCase {
    func testAuthorSavesTwoChangesInOneRequestKeepingOriginalPositions() async throws {
        let client = try makeClient()
        CannedFeedURLProtocol.handlers["/api/v1/posts/two-topic-review"] = (
            ApiFixtureLoader.data("native.posts.author-review.ratings"), 200
        )
        let response: PostEnvelope = try await client.send(.post(idOrSlug: "two-topic-review"))
        let thread = NativeCommentThreadViewModel(
            client: client,
            rootPostId: "two-topic-review",
            currentUserId: "user-1"
        )
        thread.apply(detailResponse: response)
        let post = try XCTUnwrap(thread.rootPost)
        XCTAssertEqual(post.reviewTopicRatings?.map(\.rating), [4, 2])
        var mutation = post
        mutation.reviewTopicRatings = nil
        XCTAssertEqual(
            thread.mergedMutationPost(mutation, preserving: post).reviewTopicRatings,
            post.reviewTopicRatings
        )
        mutation.reviewTopicRatings = []
        XCTAssertEqual(thread.mergedMutationPost(mutation, preserving: post).reviewTopicRatings, [])
        XCTAssertNil(ReviewRatingEditor(client: client, post: post, viewer: nil))
        XCTAssertNil(ReviewRatingEditor(client: client, post: post, viewer: "another"))
        let editor = try XCTUnwrap(ReviewRatingEditor(client: client, post: post, viewer: post.createdById))
        let path = "/api/v1/posts/\(post.id)/ratings"
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        let buttons = try editor.inspect().findAll(ViewType.Button.self)
        XCTAssertEqual(buttons.count, 11)
        try buttons[4].tap()
        try buttons[5].tap()
        XCTAssertEqual(editor.model.edits.count, 2)
        try editor.inspect().vStack().button(1).tap()
        let task = try XCTUnwrap(editor.model.saveTask)
        await task.value
        XCTAssertEqual(editor.model.message, .nativeSwiftCommonSaved)
        let requests = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == path }
        XCTAssertEqual(requests.map(\.method), ["PUT"])
        let body = try XCTUnwrap(requests.first?.body)
        let json = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(body.utf8)) as? [String: [[String: Any]]])
        XCTAssertEqual(json["expected_ratings"]?.compactMap { $0["order_index"] as? Int }, [0, 2])
        XCTAssertEqual(json["expected_ratings"]?.compactMap { $0["rating"] as? Int }, [4, 2])
        XCTAssertEqual(json["ratings"]?.compactMap { $0["rating"] as? Int }, [5, 1])
        XCTAssertEqual(json["ratings"]?.compactMap { $0["order_index"] as? Int }, [0, 2])
        XCTAssertTrue(editor.model.edits.isEmpty)
    }

    func testQuotaKeepsBothScoresAndDisplaysTheServerDeadlineOrFallback() async throws {
        let editor = try await makeEditor()
        let model = editor.model
        let path = "/api/v1/posts/\(model.postId)/ratings"
        let stars = try editor.inspect().findAll(ViewType.Button.self)
        try stars[4].tap()
        try stars[5].tap()
        let missing = Data(#"{"code":"CONTRIBUTION_QUOTA_EXCEEDED"}"#.utf8)
        for (body, header, delay) in [
            (
                Data(#"{"code":"CONTRIBUTION_QUOTA_EXCEEDED","retry_after_seconds":420}"#.utf8),
                ["Retry-After": "12"],
                420
            ),
            (
                Data(#"{"code":"CONTRIBUTION_QUOTA_EXCEEDED","retry_after_seconds":2147483648}"#.utf8),
                ["Retry-After": "12"],
                12
            ),
            (missing, ["Retry-After": "12"], 12),
            (missing, [:], 0)
        ] {
            CannedFeedURLProtocol.handlers[path] = (body, 429)
            CannedFeedURLProtocol.setResponseHeaders(header, path: path)
            let earliest = Date().addingTimeInterval(TimeInterval(delay))
            try editor.inspect().vStack().button(1).tap()
            await model.saveTask?.value
            XCTAssertEqual(model.original.map { model.edits[$0.topicId] }, [5, 1])
            XCTAssertTrue(model.canSave)
            if delay > 0 {
                let date = try XCTUnwrap(model.retryAt)
                XCTAssertGreaterThanOrEqual(date, earliest)
                XCTAssertLessThanOrEqual(date, Date().addingTimeInterval(TimeInterval(delay)))
                for (language, prefix) in [
                    ("en", "You can try again after"),
                    ("es", "Puedes volver a intentarlo después de")
                ] {
                    let locale = Locale(identifier: language)
                    let wait = UiMessages.date(date, time: .standard, locale: locale, timeZone: .current)
                    let rendered = try editor.environment(\.locale, locale).inspect()
                    XCTAssertNoThrow(try rendered.find(text: "\(prefix) \(wait)."))
                    XCTAssertEqual(model.retryAt, date)
                }
            } else {
                XCTAssertNil(model.retryAt)
                XCTAssertNoThrow(try editor.inspect().find(text: "Please try again later."))
            }
        }
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        try editor.inspect().vStack().button(1).tap()
        await model.saveTask?.value
        XCTAssertTrue(model.edits.isEmpty)
        XCTAssertEqual(model.message, .nativeSwiftCommonSaved)
    }

    func testStaleSaveReloadsScoresAndRequiresANewChoiceOnlyOnTheConflictingTopic() async throws {
        let editor = try await makeEditor()
        let model = editor.model
        let post = "/api/v1/posts/\(model.postId)"
        let path = post + "/ratings"
        CannedFeedURLProtocol.handlers[path] = (Data(#"{"message":"stale ratings"}"#.utf8), 409)
        CannedFeedURLProtocol.handlers[post] = try (refreshedRatings([3, 2]), 200)
        let stars = try editor.inspect().findAll(ViewType.Button.self)
        try stars[4].tap()
        try stars[5].tap()
        try editor.inspect().vStack().button(1).tap()
        await model.saveTask?.value
        XCTAssertEqual(model.original.map(\.rating), [3, 2])
        XCTAssertEqual(model.original.map { model.edits[$0.topicId] }, [5, 1])
        XCTAssertTrue(try editor.inspect().vStack().button(1).isDisabled())
        XCTAssertNoThrow(try editor.inspect().find(text: "Rating: 3"))
        model.save()
        await model.saveTask?.value
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PUT", "GET"])
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        try editor.inspect().findAll(ViewType.Button.self)[4].tap()
        try editor.inspect().vStack().button(1).tap()
        await model.saveTask?.value
        XCTAssertEqual(model.message, .nativeSwiftCommonSaved)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PUT", "GET", "PUT"])
        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.last?.body)
        let json = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(body.utf8)) as? [String: [[String: Any]]])
        XCTAssertEqual(json["expected_ratings"]?.compactMap { $0["rating"] as? Int }, [3, 2])
        XCTAssertEqual(json["ratings"]?.compactMap { $0["rating"] as? Int }, [5, 1])
    }

    func testRefreshRetriesOnlyReadsUntilThereIsANewEditableSnapshot() async throws {
        let editor = try await makeEditor()
        let model = editor.model
        let post = "/api/v1/posts/\(model.postId)"
        let path = post + "/ratings"
        model.select(5, for: model.original[0])
        CannedFeedURLProtocol.handlers[path] = (Data(), 409)
        CannedFeedURLProtocol.handlers[post] = (Data(), 503)
        model.save()
        await model.saveTask?.value
        XCTAssertTrue(model.needsRefresh)
        XCTAssertFalse(model.canSave)
        XCTAssertEqual(model.message, .nativeCommonSomethingWentWrong)
        model.save()
        XCTAssertNil(model.saveTask)
        model.select(1, for: model.original[0])
        XCTAssertEqual(model.edits[model.original[0].topicId], 5)
        let refresh = uiEnglish(.nativeSwiftModerationReportsReviewQueueRefresh)
        for stale in try [refreshedRatings([4, 2]), refreshedRatings([4, 3], editable: false)] {
            CannedFeedURLProtocol.handlers[post] = (stale, 200)
            try editor.inspect().find(button: refresh).tap()
            await model.saveTask?.value
            XCTAssertFalse(model.canSave)
            XCTAssertEqual(model.edits[model.original[0].topicId], 5)
        }
        CannedFeedURLProtocol.handlers[post] = try (refreshedRatings([4, 3]), 200)
        try editor.inspect().find(button: refresh).tap()
        await model.saveTask?.value
        XCTAssertEqual(model.original.map(\.rating), [4, 3])
        XCTAssertTrue(model.canSave)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PUT", "GET", "GET", "GET", "GET"])
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        try editor.inspect().vStack().button(1).tap()
        await model.saveTask?.value
        XCTAssertEqual(model.original.map(\.rating), [5, 3])
    }

    func testEachConflictingTopicRequiresAChoiceAndConvergedEditsAreClean() async throws {
        let model = try await makeEditor().model
        let post = "/api/v1/posts/\(model.postId)"
        let path = post + "/ratings"
        CannedFeedURLProtocol.handlers[path] = (Data(), 409)
        CannedFeedURLProtocol.handlers[post] = try (refreshedRatings([3, 4]), 200)
        model.select(5, for: model.original[0])
        model.select(1, for: model.original[1])
        model.save()
        await model.saveTask?.value
        XCTAssertEqual(model.conflicts.count, 2)
        model.select(3, for: model.original[0])
        XCTAssertFalse(model.canSave)
        XCTAssertEqual(model.edits.count, 1)
        model.select(1, for: model.original[1])
        XCTAssertTrue(model.canSave)
        CannedFeedURLProtocol.handlers[post] = try (refreshedRatings([3, 1]), 200)
        model.save()
        await model.saveTask?.value
        XCTAssertTrue(model.edits.isEmpty)
        XCTAssertTrue(model.conflicts.isEmpty)
        XCTAssertFalse(model.needsRefresh)
        XCTAssertFalse(model.canSave)
    }

    func testSerializationConflictAllowsRetryWithoutRereadingRatings() async throws {
        let model = try await makeEditor().model
        let path = "/api/v1/posts/\(model.postId)/ratings"
        model.select(5, for: model.original[0])
        let error = Data(#"{"code":"POST_WRITE_SERIALIZATION_CONFLICT","message":"conflict"}"#.utf8)
        CannedFeedURLProtocol.handlers[path] = (error, 409)
        model.save()
        await model.saveTask?.value
        XCTAssertTrue(model.canSave)
        XCTAssertEqual(model.message, .sharedRequestErrorPostWriteConflict)
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        model.save()
        await model.saveTask?.value
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PUT", "PUT"])
        XCTAssertEqual(model.original.map(\.rating), [5, 2])
    }

    func testSessionChangeWhileRefreshingDoesNotApplyAnotherAccountsScores() async throws {
        let model = try await makeEditor().model
        let post = "/api/v1/posts/\(model.postId)"
        let path = post + "/ratings"
        CannedFeedURLProtocol.handlers[path] = (Data(), 409)
        CannedFeedURLProtocol.handlers[post] = try (refreshedRatings([3, 1]), 200)
        let barrier = CannedFeedURLProtocol.requestBarrier(path: post, method: "GET")
        CannedFeedURLProtocol.suspendResponse(path: post)
        defer { CannedFeedURLProtocol.releaseResponse(path: post) }
        model.select(5, for: model.original[0])
        model.save()
        _ = try await barrier.wait()
        model.client.fenceSessionRequests()
        CannedFeedURLProtocol.releaseResponse(path: post)
        await model.saveTask?.value
        XCTAssertEqual(model.original.map(\.rating), [4, 2])
        model.refresh()
        model.save()
        XCTAssertNil(model.saveTask)
        XCTAssertFalse(model.canSave)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PUT", "GET"])
    }

    func testPostEditReloadCatchesUpToSavedRatingsWithoutDiscardingNextDraft() async throws {
        let client = try makeClient()
        let thread = NativeCommentThreadViewModel(
            client: client,
            rootPostId: "two-topic-review",
            currentUserId: "user-1"
        )
        CannedFeedURLProtocol.handlers["/api/v1/posts/two-topic-review"] = (
            ApiFixtureLoader.data("native.posts.author-review.ratings"), 200
        )
        let detail: PostEnvelope = try await client.send(.post(idOrSlug: "two-topic-review"))
        thread.apply(detailResponse: detail)
        let root = try XCTUnwrap(thread.rootPost)
        let editor = try XCTUnwrap(ReviewRatingEditor(client: client, post: root, viewer: thread.currentUserId))
        let path = "/api/v1/posts/\(root.id)"
        CannedFeedURLProtocol.handlers[path + "/ratings"] = (Data(), 204)
        let model = editor.model
        model.select(5, for: model.original[0])
        model.save()
        await model.saveTask?.value
        XCTAssertEqual(model.original.map(\.rating), [5, 2])
        model.select(3, for: model.original[0])

        var patch = root
        patch.reviewTopicRatings = nil
        thread.apply(mutationPost: patch)
        let before = try XCTUnwrap(thread.rootPost?.reviewTopicRatings)
        XCTAssertEqual(before.map(\.rating), [4, 2])
        CannedFeedURLProtocol.handlers[path] = try (refreshedRatings([5, 2]), 200)
        await thread.refreshAfterEdit(client: client, edit: thread.editSequence, loads: thread.loadSequence)
        let after = try XCTUnwrap(thread.rootPost?.reviewTopicRatings)
        XCTAssertEqual(after.map(\.rating), [5, 2])
        try editor.inspect().vStack().callOnChange(oldValue: before, newValue: after)
        XCTAssertEqual(model.edits[after[0].topicId], 3)
        XCTAssertTrue(model.canSave)
        try editor.inspect().vStack().button(1).tap()
        await model.saveTask?.value
        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.last?.body)
        let json = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(body.utf8)) as? [String: [[String: Any]]])
        XCTAssertEqual(json["expected_ratings"]?.compactMap { $0["rating"] as? Int }, [5, 2])
        XCTAssertEqual(json["ratings"]?.compactMap { $0["rating"] as? Int }, [3, 2])
    }

    func testExternalThreadUpdatesKeepDraftAndRequireReselectionOnlyForOverlappingChanges() async throws {
        let editor = try await makeEditor()
        let model = editor.model
        let initial = model.original
        model.select(3, for: initial[0])
        var latest = initial
        latest[1].rating = 1
        try editor.inspect().vStack().callOnChange(oldValue: initial, newValue: latest)
        XCTAssertEqual(model.original, latest)
        XCTAssertEqual(model.edits[initial[0].topicId], 3)
        XCTAssertTrue(model.canSave)
        XCTAssertNil(model.message)

        var changed = latest
        changed[0].rating = 5
        try editor.inspect().vStack().callOnChange(oldValue: latest, newValue: changed)
        XCTAssertEqual(model.edits[initial[0].topicId], 3)
        XCTAssertEqual(model.conflicts, [initial[0].topicId])
        XCTAssertFalse(model.canSave)
        var converged = changed
        converged[0].rating = 3
        try editor.inspect().vStack().callOnChange(oldValue: changed, newValue: converged)
        XCTAssertTrue(model.edits.isEmpty)
        XCTAssertTrue(model.conflicts.isEmpty)
        XCTAssertFalse(model.canSave)
    }

    func testRecoveryDistinguishesNewerIdenticalScoresFromLostAccess() async throws {
        for status in [200, 403, 404, 410] {
            let editor = try await makeEditor()
            let model = editor.model
            let post = "/api/v1/posts/\(model.postId)"
            let first = model.original[0]
            model.select(5, for: first)
            CannedFeedURLProtocol.handlers[post + "/ratings"] = (Data(), 409)
            let result = try refreshedRatings([4, 2], newer: true)
            CannedFeedURLProtocol.handlers[post] = (status == 200 ? result : Data(), status)
            model.save()
            await model.saveTask?.value
            XCTAssertFalse(model.needsRefresh)
            XCTAssertEqual(model.canSave, status == 200)
            if status == 200 {
                XCTAssertEqual(model.edits[first.topicId], 5)
                CannedFeedURLProtocol.handlers[post + "/ratings"] = (Data(), 204)
                model.save()
                await model.saveTask?.value
                XCTAssertEqual(model.original.first?.rating, 5)
            } else {
                XCTAssertThrowsError(try editor.inspect().find(ViewType.Button.self))
                model.refresh()
                XCTAssertNil(model.saveTask)
            }
        }
    }

    func testSavingProgressLastsUntilTheWriteCompletes() async throws {
        let editor = try await makeEditor()
        let model = editor.model
        let path = "/api/v1/posts/\(model.postId)/ratings"
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        let barrier = CannedFeedURLProtocol.requestBarrier(path: path, method: "PUT")
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        model.select(5, for: model.original[0])
        model.save()
        _ = try await barrier.wait()
        XCTAssertNoThrow(try editor.inspect().find(ViewType.ProgressView.self))
        CannedFeedURLProtocol.releaseResponse(path: path)
        await model.saveTask?.value
        XCTAssertThrowsError(try editor.inspect().find(ViewType.ProgressView.self))
        XCTAssertNoThrow(try editor.inspect().find(button: uiEnglish(.nativeSwiftCommonSave)))
    }

    func testPreviouslyObservedVersionCannotUnlockARejectedDraft() async throws {
        let model = try await makeEditor().model
        let post = "/api/v1/posts/\(model.postId)"
        let key = model.original[0].topicId
        let known = try refreshedRatings([4, 2], newer: true)
        CannedFeedURLProtocol.handlers[post] = (known, 200)
        let response: PostEnvelope = try await model.client.send(.post(idOrSlug: model.postId))
        try model.updateFromThread(XCTUnwrap(response.post.reviewTopicRatings))
        model.select(5, for: model.original[0])
        CannedFeedURLProtocol.handlers[post + "/ratings"] = (Data(), 409)
        CannedFeedURLProtocol.handlers[post] = try (refreshedRatings([4, 2]), 200)
        model.save()
        await model.saveTask?.value
        XCTAssertTrue(model.needsRefresh)
        CannedFeedURLProtocol.handlers[post] = (known, 200)
        model.refresh()
        await model.saveTask?.value
        XCTAssertTrue(model.needsRefresh)
        XCTAssertFalse(model.canSave)
        XCTAssertEqual(model.edits[key], 5)
    }

    private func makeEditor() async throws -> ReviewRatingEditor {
        let client = try makeClient()
        CannedFeedURLProtocol.handlers["/api/v1/posts/two-topic-review"] = (
            ApiFixtureLoader.data("native.posts.author-review.ratings"), 200
        )
        let response: PostEnvelope = try await client.send(.post(idOrSlug: "two-topic-review"))
        return try XCTUnwrap(ReviewRatingEditor(client: client, post: response.post, viewer: response.post.createdById))
    }

    private func refreshedRatings(_ scores: [Int], editable: Bool = true, newer: Bool = false) throws -> Data {
        let data = ApiFixtureLoader.data("native.posts.author-review.ratings")
        var envelope = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        var post = try XCTUnwrap(envelope["post"] as? [String: Any])
        var ratings = try XCTUnwrap(post["review_topic_ratings"] as? [[String: Any]])
        for (index, score) in scores.enumerated() {
            ratings[index]["rating"] = score
        }
        if newer { ratings[0]["updated_at"] = "2026-01-02T00:00:00Z" }
        post["can_edit_content"] = editable
        post["review_topic_ratings"] = ratings
        envelope["post"] = post
        return try JSONSerialization.data(withJSONObject: envelope)
    }
}
