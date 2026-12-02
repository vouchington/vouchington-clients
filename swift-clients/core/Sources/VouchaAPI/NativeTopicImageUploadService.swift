import Foundation
#if !canImport(Darwin)
    import FoundationNetworking
#endif
import VouchaCore
import VouchaModels

public struct NativeTopicImageUploadService {
    private static let maximumUploadBytes = 50 * 1_024 * 1_024
    let client: APIClient?
    let session: URLSession
    let maxUploadStatePolls: Int
    let uploadStatePollDelayNanoseconds: UInt64

    public init(
        client: APIClient?,
        uploadProtocolClasses: [AnyClass]? = nil,
        maxUploadStatePolls: Int = 15,
        uploadStatePollDelayNanoseconds: UInt64 = 2_000_000_000
    ) {
        self.client = client
        let configuration = URLSessionConfiguration.ephemeral
        configuration.httpShouldSetCookies = false
        configuration.httpCookieAcceptPolicy = .never
        if let uploadProtocolClasses { configuration.protocolClasses = uploadProtocolClasses }
        session = URLSession(configuration: configuration)
        self.maxUploadStatePolls = maxUploadStatePolls
        self.uploadStatePollDelayNanoseconds = uploadStatePollDelayNanoseconds
    }

    public func uploadImage(data: Data, contentType: String) async throws -> String {
        guard let client else {
            throw VouchaError.api(statusCode: 0, preconditionCode: nil)
        }
        guard data.count <= Self.maximumUploadBytes else {
            throw VouchaError.api(statusCode: 0, preconditionCode: "IMAGE_TOO_LARGE")
        }
        let uploadEnvelope: ImageUploadResponse = try await client.send(
            .imageUploadUrl(contentType: contentType, contentLength: data.count)
        )
        let upload = uploadEnvelope.upload
        do {
            try await ImageUploadService.upload(data: data, to: upload, session: session)
        } catch let ImageUploadServiceError.uploadFailed(statusCode) {
            throw VouchaError.api(statusCode: statusCode, preconditionCode: nil)
        }

        let completed: ImageUploadCompletionResponse = try await client
            .send(.completeImageUpload(imageId: upload.imageId))
        return try await waitForReadyImage(imageId: completed.image.id, client: client)
    }

    private func waitForReadyImage(imageId: String, client: APIClient) async throws -> String {
        for attempt in 0 ..< maxUploadStatePolls {
            let envelope: ImageUploadStateResponse = try await client.send(.imageUploadState(imageId: imageId))
            let state = envelope.uploadState
            if state.ready {
                return state.id
            }
            if state.blocked {
                throw VouchaError.api(statusCode: 0, preconditionCode: "IMAGE_UPLOAD_BLOCKED")
            }
            if state.uploadStatus == .failed {
                throw VouchaError.api(statusCode: 0, preconditionCode: "IMAGE_UPLOAD_FAILED")
            }
            if attempt + 1 < maxUploadStatePolls {
                try await Task.sleep(nanoseconds: uploadStatePollDelayNanoseconds)
            }
        }
        throw VouchaError.api(statusCode: 0, preconditionCode: "IMAGE_UPLOAD_TIMEOUT")
    }
}
