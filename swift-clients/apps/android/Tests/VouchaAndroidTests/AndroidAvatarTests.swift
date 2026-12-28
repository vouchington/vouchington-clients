import Foundation
#if !canImport(Darwin)
    import FoundationNetworking
#endif
@testable import VouchaAndroid
import VouchaAPI
import VouchaCore
import VouchaModels
import VouchaTestSupport
import XCTest

final class AndroidAvatarTests: XCTestCase {
    override func setUp() {
        super.setUp()
        AndroidAuthURLProtocol.resetRequests()
    }

    override func tearDown() {
        AndroidAuthURLProtocol.resetRequests()
        super.tearDown()
    }

    @MainActor
    func testSaveUsesOriginalBytesAndReturnedPlacement() async throws {
        let model = try makeModel { bytes, type in
            XCTAssertEqual(bytes, Data([1, 2]))
            XCTAssertEqual(type, "image/png")
            return try Self.uploadState(blocked: false)
        }
        await model.load()
        await model.choose { Self.selection }
        XCTAssertEqual(AndroidAuthURLProtocol.requestSnapshot().count, 1)
        await model.save()
        let requests = AndroidAuthURLProtocol.requestSnapshot()
        XCTAssertEqual(requests.map(\.httpMethod), ["GET", "PATCH"])
        let body = try XCTUnwrap(requests.last?.httpBody)
        let patch = try JSONDecoder().decode([String: String].self, from: body)
        XCTAssertEqual(patch, ["profile_image_id": "00000000-0000-7000-8000-000000000201"])
        XCTAssertNil(model.selection)
        XCTAssertEqual(model.message, .nativeSwiftCommonSaved)
        let config = AppConfig.from(environment: ["VOUCHA_IMAGE_BASE_URL": "https://custom.example.test"])
        let url = try XCTUnwrap(model.avatarURL(config: config))
        XCTAssertEqual(url.host, "custom.example.test")
        XCTAssertEqual(
            url.path,
            "/images/placements/00000000-0000-7000-8000-000000000301/2/00000000-0000-7000-8000-000000000201"
        )
    }

    @MainActor
    func testWithheldPlacementDoesNotDisplayLegacyImageID() async throws {
        let model = try makeModel(withholdPlacement: true)
        await model.load()
        XCTAssertNotNil(model.user?.profileImageId)
        XCTAssertNil(model.avatarURL(config: .shared))
    }

    @MainActor
    func testReplaceCancelDiscardAndLatePickerResult() async throws {
        let model = try makeModel()
        await model.load()
        await model.choose { Self.selection }
        await model.choose { nil }
        XCTAssertEqual(model.selection?.preview, Data([8]))
        await model.choose { AndroidAvatarSelection(bytes: Data([9]), contentType: "image/gif", preview: nil) }
        XCTAssertNil(model.selection?.preview)
        XCTAssertEqual(model.selection?.bytes, Data([9]))
        model.discard()
        XCTAssertNil(model.selection)
        await model.choose {
            model.reset()
            return Self.selection
        }
        XCTAssertNil(model.selection)
        XCTAssertNil(model.user)
        XCTAssertFalse(model.busy)
        XCTAssertEqual(AndroidAuthURLProtocol.requestSnapshot().count, 1)
    }

    @MainActor
    func testBlockedUploadCannotPatchIdentity() async throws {
        let model = try makeModel { _, _ in try Self.uploadState(blocked: true) }
        await model.load()
        await model.choose { Self.selection }
        await model.save()
        XCTAssertEqual(model.message, .nativeSwiftImageSelectionBlocked)
        XCTAssertNil(model.selection)
        XCTAssertEqual(AndroidAuthURLProtocol.requestSnapshot().count, 1)
    }

    @MainActor
    func testReplacementSessionDuringUploadCannotReceivePatch() async throws {
        let client = try makeClient()
        let model = try makeModel(client: client) { _, _ in
            client.fenceSessionRequests()
            return try Self.uploadState(blocked: false)
        }
        await model.load()
        await model.choose { Self.selection }
        await model.save()
        XCTAssertNil(model.selection)
        XCTAssertNil(model.user)
        XCTAssertNil(model.message)
        XCTAssertEqual(AndroidAuthURLProtocol.requestSnapshot().count, 1)
    }

    private static let selection = AndroidAvatarSelection(
        bytes: Data([1, 2]), contentType: "image/png", preview: Data([8])
    )

    private static func uploadState(blocked: Bool) throws -> ImageUploadState {
        let data = Data("""
        {"id":"00000000-0000-7000-8000-000000000201","uploadStatus":"complete","ready":true,"blocked":\(blocked)}
        """.utf8)
        return try JSONDecoder().decode(ImageUploadState.self, from: data)
    }

    private func makeClient() throws -> APIClient {
        try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "https://example.test"))),
            cookieStorage: XCTUnwrap(URLSessionConfiguration.ephemeral.httpCookieStorage),
            protocolClasses: [AndroidAuthURLProtocol.self]
        )
    }

    @MainActor
    private func makeModel(
        client: APIClient? = nil,
        withholdPlacement: Bool = false,
        upload: AndroidAvatarModel.Upload? = nil
    ) throws -> AndroidAvatarModel {
        let fixture = "api-fixtures/v1/responses/swift.my.identity.default.json"
        let root = try ContractRoot.url(requiredPaths: [fixture])
        var data = try Data(contentsOf: ContractRoot.requiredURL(fixture, root: root))
        if withholdPlacement {
            let body = try JSONSerialization.jsonObject(with: data) as? [String: Any]
            var identity = try XCTUnwrap(body?["identity"] as? [String: Any])
            identity.removeValue(forKey: "profile_image_placement")
            data = try JSONSerialization.data(withJSONObject: ["identity": identity])
        }
        AndroidAuthURLProtocol.setIdentity(data)
        let client = try client ?? makeClient()
        return AndroidAvatarModel(client: client, userID: "user-abc", epoch: client.sessionEpoch, upload: upload)
    }
}

final class AndroidAvatarSelectionTests: XCTestCase {
    func testChunkAssemblyRetainsOriginalAndOptionalThumbnail() throws {
        let chunk = Data(repeating: 3, count: 256 * 1_024)
        var offsets: [Int] = []
        let response = #"{"status":"selected","length":262145,"contentType":"image/png","preview":"BA=="}"#
        let selection = try XCTUnwrap(AndroidAvatarSelection.decode(response) { offset in
            offsets.append(offset)
            return (offset == 0 ? chunk : Data([9])).base64EncodedString()
        })
        XCTAssertEqual(offsets, [0, chunk.count])
        XCTAssertEqual(selection.bytes, chunk + Data([9]))
        XCTAssertEqual(selection.preview, Data([4]))
        XCTAssertEqual(selection.contentType, "image/png")
        let noThumbnail = #"{"status":"selected","length":1,"contentType":"image/png"}"#
        let fallback = try XCTUnwrap(AndroidAvatarSelection.decode(noThumbnail) { _ in "AA==" })
        XCTAssertEqual(fallback.bytes, Data([0]))
        XCTAssertNil(fallback.preview)
    }

    func testRejectedPickerMetadataCannotReadBytesAndTruncationFailsClosed() throws {
        let noRead: (Int) -> String = { _ in
            XCTFail("Unexpected byte read")
            return ""
        }
        XCTAssertNil(try AndroidAvatarSelection.decode(#"{"status":"cancelled"}"#, readChunk: noRead))
        for response in [
            #"{"status":"tooLarge"}"#,
            #"{"status":"unsupported"}"#,
            #"{"status":"failed"}"#,
            #"{"status":"selected","length":52428801,"contentType":"image/png"}"#,
            #"{"status":"selected","length":8,"contentType":"text/plain"}"#,
            #"{"status":"selected","length":0,"contentType":"image/jpeg"}"#
        ] {
            XCTAssertThrowsError(try AndroidAvatarSelection.decode(response, readChunk: noRead))
        }
        let response = #"{"status":"selected","length":2,"contentType":"image/gif"}"#
        for chunk in ["", "AA==", "AAAA", "invalid"] {
            XCTAssertThrowsError(try AndroidAvatarSelection.decode(response) { _ in chunk })
        }
    }
}
