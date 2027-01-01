import Foundation
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class FederationSettingsTests: NativeRouteSurfaceViewModelTestCase, CompleteSettingsResponseSeeding {
    private let path = "/api/v1/users/user-1"
    private let key = "is_fediverse_federation_enabled"

    func testSavedAddressAndOptOutRemainAvailableWhenFlagTurnsOff() async throws {
        let client = try makeClient()
        let model = SettingsViewModel(client: client)
        try model.apply(identity: JSONDecoder.vouchaFixtureDecoder.decode(
            PrivateUser.self, from: PrivateUserTestFixture.userData(overrides: [key: false])
        ))
        model.username = "draft"
        let off = SettingsSurface(viewModel: model)
        let on = SettingsSurface(viewModel: model, fediverseEnabled: true)
        XCTAssertThrowsError(try off.federationSection.inspect().find(ViewType.Toggle.self))
        XCTAssertNoThrow(try on.federationSection.inspect().find(text: "@alice@localhost"))
        let epoch = client.sessionEpoch
        await model.saveFederation(true, owner: "user-1", epoch: epoch, allowOptIn: false)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 0)
        for value in [true, false] {
            CannedFeedURLProtocol.handlers[path] = (PrivateUserTestFixture.userEnvelope(overrides: [key: value]), 200)
            await model.saveFederation(value, owner: "user-1", epoch: epoch, allowOptIn: value)
            let request = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.last)
            XCTAssertEqual(request.url.path, path)
            let data = try XCTUnwrap(request.body?.data(using: .utf8))
            XCTAssertEqual(try JSONDecoder().decode([String: Bool].self, from: data), [key: value])
            XCTAssertEqual(model.username, "draft")
            XCTAssertEqual(model.identity?.fediverseFederationEnabled, value)
            if value {
                XCTAssertTrue(try off.federationSection.inspect().find(ViewType.Toggle.self).isOn())
            }
        }
    }

    func testUsernameIsRequiredAndRefusalKeepsSettingOff() async throws {
        let client = try makeClient()
        let model = SettingsViewModel(client: client)
        try model.apply(identity: JSONDecoder.vouchaFixtureDecoder.decode(
            PrivateUser.self, from: PrivateUserTestFixture.userData(overrides: ["username": NSNull(), key: false])
        ))
        let screen = SettingsSurface(viewModel: model, fediverseEnabled: true)
        XCTAssertTrue(try screen.federationSection.inspect().find(ViewType.Toggle.self).isDisabled())
        await model.saveFederation(true, owner: "user-1", epoch: client.sessionEpoch, allowOptIn: true)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 0)
        try model.apply(identity: JSONDecoder.vouchaFixtureDecoder.decode(
            PrivateUser.self, from: PrivateUserTestFixture.userData(overrides: [key: false])
        ))
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 503)
        await model.saveFederation(true, owner: "user-1", epoch: client.sessionEpoch, allowOptIn: true)
        XCTAssertFalse(try screen.federationSection.inspect().find(ViewType.Toggle.self).isOn())
        XCTAssertNoThrow(try screen.statusBanner.inspect().find(text: "Your change was not saved. Try again."))
    }

    func testRefreshFinishesBeforeFederationSave() async throws {
        try await overlap(refreshFirst: true)
    }

    func testSaveFinishesWhileRefreshStillHasOldPreference() async throws {
        try await overlap(refreshFirst: false)
    }

    func testRefusalDuringRefreshKeepsTheLoadedPreference() async throws {
        try await overlap(refreshFirst: false, refused: true)
    }

    func testOldFederationReplyCannotMoveToNewAccount() async throws {
        try await overlap(refreshFirst: true, owner: "user-2")
    }

    private func overlap(refreshFirst: Bool, owner: String = "user-1", refused: Bool = false) async throws {
        seedSettingsResponses()
        let client = try makeClient()
        let model = SettingsViewModel(client: client)
        let screen = SettingsSurface(viewModel: model, fediverseEnabled: true)
        let identityPath = "/api/v1/my/identity"
        CannedFeedURLProtocol.handlers[identityPath] = (
            PrivateUserTestFixture.identityEnvelope(overrides: [key: false]),
            200
        )
        await model.load()
        CannedFeedURLProtocol.handlers[path] = refused
            ? (Data("{}".utf8), 503)
            : (PrivateUserTestFixture.userEnvelope(overrides: [key: true]), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)
        CannedFeedURLProtocol.suspendResponse(path: identityPath)
        defer {
            CannedFeedURLProtocol.releaseResponse(path: path)
            CannedFeedURLProtocol.releaseResponse(path: identityPath)
        }
        let patch = CannedFeedURLProtocol.requestBarrier(path: path, method: "PATCH")
        let epoch = client.sessionEpoch
        let save = Task { await model.saveFederation(true, owner: "user-1", epoch: epoch, allowOptIn: true) }
        _ = try await patch.wait()
        CannedFeedURLProtocol.handlers[identityPath] = (
            PrivateUserTestFixture.identityEnvelope(id: owner, username: "renamed", overrides: [key: false]), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/users/user-2/data-request"] = (Data("{}".utf8), 404)
        let read = CannedFeedURLProtocol.requestBarrier(path: identityPath, method: "GET")
        let refresh = Task { await model.load() }
        _ = try await read.wait()
        if refreshFirst {
            CannedFeedURLProtocol.releaseResponse(path: identityPath)
            await refresh.value
            if owner == "user-1" {
                XCTAssertTrue(try screen.federationSection.inspect().find(ViewType.Toggle.self).isDisabled())
            }
        }
        CannedFeedURLProtocol.releaseResponse(path: path)
        if refreshFirst, owner == "user-1" {
            await model.saveFederation(true, owner: owner, epoch: epoch, allowOptIn: true)
        }
        await save.value
        if !refreshFirst {
            CannedFeedURLProtocol.releaseResponse(path: identityPath)
            await refresh.value
        }
        XCTAssertEqual(model.identity?.id, owner)
        XCTAssertEqual(model.identity?.username, "renamed")
        let toggle = try screen.federationSection.inspect().find(ViewType.Toggle.self)
        XCTAssertEqual(try toggle.isOn(), !refused && owner == "user-1")
        XCTAssertFalse(try toggle.isDisabled())
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
        if refused {
            XCTAssertNoThrow(try screen.statusBanner.inspect().find(text: "Your change was not saved. Try again."))
        } else if owner != "user-1" {
            XCTAssertNil(model.statusMessage)
        } else {
            // A later independent read must still pick up a change made on another client.
            await model.load()
            XCTAssertFalse(try screen.federationSection.inspect().find(ViewType.Toggle.self).isOn())
            XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
        }
    }
}
