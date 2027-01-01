import Foundation
import ViewInspector
import VouchaAuth
@testable import VouchaFeatures
import XCTest

@MainActor
final class SettingsViewModelLocaleTests: NativeRouteSurfaceViewModelTestCase {
    func testSavedShareAudienceUpdatesTheActiveDisclosure() async throws {
        seedLocaleSettingsResponses(uiLocaleJSON: "null")
        let client = try makeClient()
        let session = SessionManager(client: client)
        await session.restoreSession()
        let model = SettingsViewModel(client: client)
        await model.load()
        XCTAssertEqual(session.sharesVisibility, .followers)
        XCTAssertEqual(model.sharesVisibility, .followers)
        model.sharesVisibility = .nobody
        CannedFeedURLProtocol.handlers["/api/v1/users/user-1"] = (
            PrivateUserTestFixture.userEnvelope(
                profileImageId: "image-1", overrides: ["shares_visibility": "nobody"]
            ), 200
        )
        let identityPath = "/api/v1/my/identity"
        let barrier = CannedFeedURLProtocol.requestBarrier(path: identityPath, method: "GET")
        CannedFeedURLProtocol.suspendResponse(path: identityPath)
        defer { CannedFeedURLProtocol.discardPendingResponses() }
        let stale = Task { await session.refresh() }
        _ = try await barrier.wait()
        await model.savePrivacy(session: session)
        CannedFeedURLProtocol.releaseResponse(path: identityPath)
        _ = await stale.value
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies.last??.contains(#""shares_visibility":"nobody""#) == true)
        XCTAssertEqual(model.identity?.sharesVisibility, .nobody)
        XCTAssertEqual(session.sharesVisibility, .nobody)
    }

    func testConfirmedAudienceWinsOverOverlappingSettingsReload() async throws {
        seedLocaleSettingsResponses(uiLocaleJSON: "null")
        let client = try makeClient()
        let session = SessionManager(client: client)
        await session.restoreSession()
        let model = SettingsViewModel(client: client)
        await model.load()
        XCTAssertEqual(session.sharesVisibility, .followers)
        XCTAssertEqual(model.sharesVisibility, .followers)
        model.sharesVisibility = .nobody
        CannedFeedURLProtocol.handlers["/api/v1/users/user-1"] = (
            PrivateUserTestFixture.userEnvelope(
                profileImageId: "image-1", overrides: ["shares_visibility": "nobody"]
            ), 200
        )
        let path = "/api/v1/users/user-1"
        let write = CannedFeedURLProtocol.requestBarrier(path: path, method: "PATCH")
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.discardPendingResponses() }
        let save = Task { await model.savePrivacy(session: session) }
        _ = try await write.wait()
        let read = "/api/v1/my/identity"
        let stale = CannedFeedURLProtocol.requestBarrier(path: read, method: "GET")
        CannedFeedURLProtocol.suspendResponse(path: read)
        let reload = Task { await model.load() }
        _ = try await stale.wait()
        XCTAssertNil(model.identity)
        CannedFeedURLProtocol.releaseResponse(path: path)
        await save.value
        XCTAssertEqual(session.sharesVisibility, .nobody)
        CannedFeedURLProtocol.releaseResponse(path: read)
        await reload.value
        XCTAssertEqual(model.sharesVisibility, .nobody)
        XCTAssertEqual(model.identity?.sharesVisibility, .nobody)
        await model.load()
        XCTAssertEqual(model.sharesVisibility, .followers)
    }

    func testPrivacyControlsRemainDisabledUntilTheWriteFinishes() async throws {
        seedLocaleSettingsResponses(uiLocaleJSON: "null")
        let model = try SettingsViewModel(client: makeClient())
        await model.load()
        let surface = SettingsSurface(viewModel: model)
        model.sharesVisibility = .nobody
        let path = "/api/v1/users/user-1"
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 503)
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        let write = CannedFeedURLProtocol.requestBarrier(path: path, method: "PATCH")
        let pending = Task { await model.savePrivacy() }
        _ = try await write.wait()
        let controls = try surface.privacySection.inspect()
        let pickers = controls.findAll(ViewType.Picker.self)
        XCTAssertTrue(pickers.contains { (try? $0.labelView().text().string()) == "Who can see your shares?" })
        XCTAssertTrue(pickers.allSatisfy { $0.isDisabled() })
        XCTAssertTrue(try controls.find(ViewType.Toggle.self).isDisabled())
        CannedFeedURLProtocol.releaseResponse(path: path)
        await pending.value
        let restored = try surface.privacySection.inspect()
        XCTAssertFalse(try restored.find(ViewType.Picker.self).isDisabled())
        XCTAssertFalse(try restored.find(ViewType.Toggle.self).isDisabled())
        XCTAssertEqual(model.sharesVisibility, .nobody)
    }

    func testRefreshCannotUnlockOrReplacePendingPrivacyDraft() async throws {
        for writeFirst in [false, true] {
            seedLocaleSettingsResponses(uiLocaleJSON: "null")
            let model = try SettingsViewModel(client: makeClient())
            await model.load()
            let surface = SettingsSurface(viewModel: model)
            model.sharesVisibility = .nobody
            model.thirdPartyMarketing = false
            model.uiLocale = "es"
            let path = "/api/v1/users/user-1"
            let identity = "/api/v1/my/identity"
            CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 503)
            let write = CannedFeedURLProtocol.requestBarrier(path: path, method: "PATCH")
            CannedFeedURLProtocol.suspendResponse(path: path)
            defer { CannedFeedURLProtocol.discardPendingResponses() }
            let save = Task { await model.savePrivacy() }
            _ = try await write.wait()
            let read = CannedFeedURLProtocol.requestBarrier(path: identity, method: "GET")
            CannedFeedURLProtocol.suspendResponse(path: identity)
            let refresh = Task { await model.load() }
            _ = try await read.wait()
            if writeFirst {
                CannedFeedURLProtocol.releaseResponse(path: path)
                await save.value
            }
            CannedFeedURLProtocol.releaseResponse(path: identity)
            await refresh.value
            if !writeFirst {
                let controls = try surface.privacySection.inspect()
                let pickers = controls.findAll(ViewType.Picker.self)
                XCTAssertFalse(pickers.isEmpty)
                XCTAssertTrue(pickers.allSatisfy { $0.isDisabled() })
                let toggles = controls.findAll(ViewType.Toggle.self)
                XCTAssertEqual(toggles.count, 2)
                XCTAssertTrue(toggles.allSatisfy { $0.isDisabled() })
                XCTAssertTrue(try controls.find(button: "Save Privacy").isDisabled())
                XCTAssertEqual(model.sharesVisibility, .nobody)
                CannedFeedURLProtocol.releaseResponse(path: path)
                await save.value
            }
            XCTAssertEqual(model.sharesVisibility, .nobody)
            XCTAssertFalse(model.thirdPartyMarketing)
            XCTAssertEqual(model.uiLocale, "es")
            XCTAssertFalse(try surface.privacySection.inspect().find(button: "Save Privacy").isDisabled())
            CannedFeedURLProtocol.reset()
        }
    }

    func testNewAccountDoesNotInheritPendingDraftOrFailure() async throws {
        seedLocaleSettingsResponses(uiLocaleJSON: "null")
        let model = try SettingsViewModel(client: makeClient())
        await model.load()
        model.sharesVisibility = .nobody
        let path = "/api/v1/users/user-1"
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 503)
        let write = CannedFeedURLProtocol.requestBarrier(path: path, method: "PATCH")
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.discardPendingResponses() }
        let save = Task { await model.savePrivacy() }
        _ = try await write.wait()
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
            PrivateUserTestFixture.identityEnvelope(id: "user-2", overrides: ["shares_visibility": "everyone"]), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/users/user-2/data-request"] = (Data("{}".utf8), 404)
        await model.load()
        XCTAssertEqual(model.identity?.id, "user-2")
        XCTAssertEqual(model.sharesVisibility, .everyone)
        let surface = SettingsSurface(viewModel: model)
        XCTAssertFalse(try surface.privacySection.inspect().find(button: "Save Privacy").isDisabled())
        CannedFeedURLProtocol.releaseResponse(path: path)
        await save.value
        XCTAssertNil(model.statusMessage)
        XCTAssertEqual(model.sharesVisibility, .everyone)
    }

    func testPrivacySaveDoesNotPublishAnotherAccountsAudience() async throws {
        seedLocaleSettingsResponses(uiLocaleJSON: "null")
        let client = try makeClient()
        let session = SessionManager(client: client)
        await session.restoreSession()
        let model = SettingsViewModel(client: client)
        await model.load()
        model.sharesVisibility = .everyone
        CannedFeedURLProtocol.handlers["/api/v1/users/user-1"] = (
            PrivateUserTestFixture.userEnvelope(id: "other", overrides: ["shares_visibility": "everyone"]), 200
        )
        await model.savePrivacy(session: session)
        XCTAssertEqual(model.identity?.id, "user-1")
        XCTAssertEqual(session.sharesVisibility, .followers)
        XCTAssertNil(model.statusMessage)
    }

    func testPrivacySavePreservesServerDefaultLocale() async throws {
        seedLocaleSettingsResponses(uiLocaleJSON: "null")
        let viewModel = try SettingsViewModel(client: makeClient())
        await viewModel.load()

        viewModel.followsVisibility = .everyone
        CannedFeedURLProtocol.handlers["/api/v1/users/user-1"] = (
            PrivateUserTestFixture.userEnvelope(
                profileImageId: "image-1",
                overrides: settingsOverrides(uiLocale: NSNull(), followsVisibility: "everyone")
            ),
            200
        )

        await viewModel.savePrivacy()

        XCTAssertEqual(viewModel.uiLocale, SettingsViewModel.siteDefaultUiLocale)
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies.last??.contains(#""follows_visibility":"everyone""#) == true)
        XCTAssertFalse(CannedFeedURLProtocol.capturedBodies.last??.contains(#""ui_locale""#) == true)
        XCTAssertFalse(CannedFeedURLProtocol.capturedBodies.last??.contains("shares_visibility") == true)
    }

    func testPrivacySaveCanRestoreServerDefaultLocale() async throws {
        seedLocaleSettingsResponses(uiLocaleJSON: #""fr""#)
        let viewModel = try SettingsViewModel(client: makeClient())
        await viewModel.load()

        viewModel.uiLocale = SettingsViewModel.siteDefaultUiLocale
        CannedFeedURLProtocol.handlers["/api/v1/users/user-1"] = (
            PrivateUserTestFixture.userEnvelope(
                profileImageId: "image-1",
                overrides: settingsOverrides(uiLocale: NSNull(), followsVisibility: "followers")
            ),
            200
        )

        await viewModel.savePrivacy()

        XCTAssertEqual(viewModel.uiLocale, SettingsViewModel.siteDefaultUiLocale)
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies.last??.contains(#""ui_locale":null"#) == true)
    }

    private func seedLocaleSettingsResponses(uiLocaleJSON: String) {
        let uiLocale: Any = uiLocaleJSON == "null"
            ? NSNull()
            : String(uiLocaleJSON.dropFirst().dropLast())
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
            PrivateUserTestFixture.identityEnvelope(
                profileImageId: "image-1",
                overrides: settingsOverrides(uiLocale: uiLocale, followsVisibility: "followers")
            ),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/my/profile"] = (
            Data(#"{"profile":{"id":"user-1","markdown":"Native bio"}}"#.utf8),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/my/profile/links"] = (
            Data(#"{"results":[],"page_info":{"has_next_page":false,"end_cursor":null,"start_cursor":null}}"#.utf8),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/my/api-keys"] = (
            Data(#"{"results":[],"page_info":{"has_next_page":false,"end_cursor":null,"start_cursor":null}}"#.utf8),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/push-subscriptions"] = (
            Data(#"{"results":[],"page_info":{"has_next_page":false,"end_cursor":null,"start_cursor":null}}"#.utf8),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/auth/sessions"] = (
            Data(#"{"results":[],"page_info":{"has_next_page":false,"end_cursor":null,"start_cursor":null}}"#.utf8),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/memberships/me"] = (Data(#"{"membership":null}"#.utf8), 200)
        CannedFeedURLProtocol.handlers["/api/v1/memberships/plans"] = (Data(#"{"products":[]}"#.utf8), 200)
        CannedFeedURLProtocol.handlers["/api/v1/users/user-1/data-request"] = (Data("{}".utf8), 404)
    }

    private func settingsOverrides(uiLocale: Any, followsVisibility: String) -> [String: Any] {
        [
            "use_display_name_from": "github",
            "cards_visibility": "users",
            "rewards_program_statuses_visibility": "users",
            "spending_categories_visibility": "nobody",
            "follows_visibility": followsVisibility,
            "community_memberships_visibility": "users",
            "followers_visibility": "followers",
            "shares_visibility": "followers",
            "ui_locale": uiLocale,
            "default_post_broadcast": "followers",
            "default_post_privacy": "private",
            "processing_restricted_at": "2026-03-01T00:00:00Z",
            "third_party_marketing": true
        ]
    }
}
