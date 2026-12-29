import Foundation
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class FederationSettingsTests: NativeRouteSurfaceViewModelTestCase {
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
}
