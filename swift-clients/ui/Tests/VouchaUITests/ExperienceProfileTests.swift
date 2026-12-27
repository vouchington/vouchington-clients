import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class ExperienceProfileTests: NativeRouteSurfaceViewModelTestCase {
    private let subjects = "/api/v1/my/experience-subjects"
    private let profile = "/api/v1/my/financial-profile"
    private let posts = "/api/v1/posts"
    private let member = "70000000-0000-7000-8000-000000005611"
    private let awaiting = "70000000-0000-7000-8000-000000005612"
    private let postId = "70000000-0000-7000-8000-000000005613"
    private var records: String {
        "/api/v1/my/experience-profile-records/\(postId)"
    }

    private func composer() async throws -> NativePostComposeViewModel {
        let model = try NativePostComposeViewModel(
            client: makeClient(),
            initialPostType: .experience,
            currentUserId: "self"
        )
        CannedFeedURLProtocol.handlers[subjects] = (ApiFixtureLoader.data("native.my.experience-subjects"), 200)
        CannedFeedURLProtocol.handlers[profile] = (ApiFixtureLoader.data("native.my.financial-profile.self"), 200)
        CannedFeedURLProtocol.handlers["/api/v1/topics"] = (
            ApiFixtureLoader.data("native.topics.search.experience"),
            200
        )
        model.topicSearch.query = "card"
        await model.loadTopics()
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.query, "limit=25&q=card")
        let card = try XCTUnwrap(model.topicSearch.pages.items.first)
        model.topicSearch.query = ""
        XCTAssertTrue(model.topicSearch.pages.items.isEmpty)
        model.addTopic(card)
        model.addTopic(card)
        XCTAssertEqual(model.experience.topics.count, 1)
        XCTAssertEqual(model.experienceTemplateKey, .creditCard)
        model.title = "Card application"
        model.bodyText = "The application was approved."
        model.turnstileToken = "proof"
        await model.loadExperienceProfile()
        XCTAssertTrue(model.canSaveExperienceProfile)
        XCTAssertNil(CannedFeedURLProtocol.capturedURLs.last?.query)
        CannedFeedURLProtocol.handlers[profile] = (ApiFixtureLoader.data("native.my.financial-profile.member"), 200)
        CannedFeedURLProtocol.handlers[posts] = (ApiFixtureLoader.data("native.posts.experience.create"), 201)
        return model
    }

    func testHouseholdMemberPrefillAndAccessRestrictions() async throws {
        let model = try await composer()
        model.selectSubject(member)
        await model.loadExperienceProfile()
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.query, "subject_individual_id=\(member)")
        XCTAssertEqual(model.experience.finances.score, "670-739")
        XCTAssertEqual(model.experience.finances.inquiries, "3")
        XCTAssertEqual(model.experience.finances.opened, "2")
        XCTAssertEqual(model.experience.finances.years, "10")
        model.experience.attempt = "apply"
        model.experience.result = "approved"
        model.experience.saveApproval = true
        model.experience.saveProfile = true
        XCTAssertTrue(model.canSaveApproval)
        model.selectSubject(awaiting)
        await model.loadExperienceProfile()

        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(profile), 2)
        XCTAssertNil(model.profileState.profile)
        XCTAssertTrue(model.experience.finances.score.isEmpty)
        XCTAssertTrue(model.experience.finances.minimum.isEmpty)
        XCTAssertFalse(model.experience.saveApproval)
        XCTAssertFalse(model.experience.saveProfile)
        XCTAssertFalse(model.canSaveExperienceProfile)
        let view = NativeExperienceFields(viewModel: model).environment(\.locale, Locale(identifier: "en"))
        let message = UiMessages.string(.settingsHouseholdFinancialAccessExperienceNotAllowed, locale: .english)
        XCTAssertNoThrow(try view.inspect().find(text: message))
        model.experience.attempt = "apply"
        model.experience.result = "approved"
        await model.publish()
        XCTAssertEqual(model.publishedPostId, postId)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(profile), 2)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(records), 0)
        XCTAssertTrue(try XCTUnwrap(CannedFeedURLProtocol.capturedBodies.last ?? nil).contains(awaiting))
    }

    func testPartialFailureNeverRepeatsPostOrSkipsIndependentApproval() async throws {
        let model = try await composer()
        model.selectSubject(member)
        await model.loadExperienceProfile()
        model.experience.attempt = "apply"
        model.experience.result = "approved"
        model.experience.finances.score = "740-799"
        model.experience.saveProfile = true
        model.experience.saveApproval = true
        CannedFeedURLProtocol.handlers[profile] = (Data("{}".utf8), 403)
        CannedFeedURLProtocol.handlers[records] = (
            ApiFixtureLoader.data("native.my.experience-profile-records.save"),
            200
        )
        await model.publish()
        await model.publish()

        XCTAssertEqual(model.publishedPostId, postId)
        XCTAssertEqual(model.profileFailures, [.extractedActionsThePostWasSavedTheFinancialEc6289ad])
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(posts), 1)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(records), 1)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods.suffix(3), ["POST", "PUT", "PUT"])
        let urls = CannedFeedURLProtocol.capturedURLs
        XCTAssertEqual(urls.dropLast().last?.query, "experience_post_id=\(postId)")
        let bodies = CannedFeedURLProtocol.capturedBodies.compactMap { $0 }
        let create = try XCTUnwrap(bodies.first)
        XCTAssertTrue(create.contains(member))
        XCTAssertTrue(create.contains(#""hard_inquiries_12m":3"#))
        XCTAssertTrue(create.contains(#""amount":7500000"#))
        XCTAssertTrue(create.contains(#""amount":2500000"#))
        XCTAssertTrue(try XCTUnwrap(bodies.dropFirst().first).contains("740-799"))
    }

    func testSelfPostOmitsSubjectAndSavesOnlyTheSelectedProfile() async throws {
        let model = try await composer()
        model.experience.attempt = "apply"
        model.experience.result = "approved"
        model.experience.finances.score = "740-799"
        model.experience.saveProfile = true
        CannedFeedURLProtocol.handlers[profile] = (ApiFixtureLoader.data("native.my.financial-profile.update"), 200)
        await model.publish()
        XCTAssertEqual(model.publishedPostId, postId)
        XCTAssertEqual(model.profileFailures, [])
        XCTAssertFalse(try XCTUnwrap(CannedFeedURLProtocol.capturedBodies.compactMap { $0 }.first)
            .contains("subject_individual_id"))
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(records), 0)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.query, "experience_post_id=\(postId)")
    }

    func testDelayedProfileCannotPrefillAnotherSubject() async throws {
        let model = try await composer()
        model.selectSubject(member)
        CannedFeedURLProtocol.suspendResponse(path: profile)
        let loading = Task { await model.loadExperienceProfile() }
        let waiting = await CannedFeedURLProtocol.waitForSuspendedResponse(path: profile)
        XCTAssertTrue(waiting)
        model.selectSubject(awaiting)
        CannedFeedURLProtocol.releaseResponse(path: profile)
        await loading.value
        XCTAssertNil(model.profileState.profile)
        XCTAssertTrue(model.experience.finances.score.isEmpty)
        XCTAssertFalse(model.canSaveApproval)
    }

    func testProfileFailureIsRetryableAndCannotOptInBeforeRecovery() async throws {
        let model = try await composer()
        model.selectSubject(member)
        CannedFeedURLProtocol.handlers[profile] = (Data("{}".utf8), 403)
        await model.loadExperienceProfile()
        XCTAssertTrue(model.profileState.failed)
        XCTAssertFalse(model.canSaveExperienceProfile)
        CannedFeedURLProtocol.handlers[profile] = (ApiFixtureLoader.data("native.my.financial-profile.member"), 200)
        await model.loadExperienceProfile()
        XCTAssertFalse(model.profileState.failed)
        XCTAssertTrue(model.canSaveExperienceProfile)
        XCTAssertFalse(model.experience.saveProfile)
        XCTAssertEqual(model.experience.finances.score, "670-739")
    }

    func testSignedOutComposerReadsNoHouseholdData() async throws {
        let model = try NativePostComposeViewModel(client: makeClient(), initialPostType: .experience)
        await model.loadExperienceProfile()
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(subjects), 0)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(profile), 0)
        XCTAssertFalse(model.canSaveExperienceProfile)
    }

    func testAccountChangeRejectsWritesAndProfileReads() async throws {
        let model = try await composer()
        model.selectSubject(member)
        model.client?.fenceSessionRequests()
        await model.loadExperienceProfile()
        model.experience.attempt = "apply"
        model.experience.result = "approved"
        await model.publish()
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(profile), 1)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(posts), 0)
    }
}
