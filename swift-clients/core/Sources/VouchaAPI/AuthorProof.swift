import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif

/// The author view never needs reviewer identifiers, case data, or the uploaded attachment.
public struct AuthorProofStatus: Decodable, Sendable {
    public let hasProof: Bool
    public let proofVerified: Bool
    public let proofRequestedUntil: Date?
    public let legalHold: Bool
}

public struct AuthorProofFile: Sendable {
    public static let maximumBytes = 1_024 * 1_024
    fileprivate let data: Data

    public init?(_ data: Data) {
        guard data.count <= Self.maximumBytes,
              data.starts(with: [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])
              || data.starts(with: [0xFF, 0xD8, 0xFF])
              || data.starts(with: "%PDF-".utf8) else { return nil }
        self.data = data
    }
}

public extension Endpoint {
    static func authorProof(postId: String) -> Endpoint {
        Endpoint(.GET, path: "/api/v1/posts/\(pathSegment(postId))/proof")
    }
}

/// Only the message of a refused proof write may reach the author, never diagnostics or a file path.
public struct AuthorProofRefusal: Error {
    public let message: String

    fileprivate init?(status: Int, data: Data, decoder: JSONDecoder) {
        struct Message: Decodable { let message: String }
        struct Envelope: Decodable { let error: Message }
        guard (400 ..< 500).contains(status), status != 401, status != 408 else { return nil }
        let reason = (try? decoder.decode(Envelope.self, from: data).error.message)
            ?? (try? decoder.decode(Message.self, from: data).message)
        guard let reason, reason.rangeOfCharacter(from: .controlCharacters) == nil,
              !reason.contains("/"), !reason.contains("\\"),
              !reason.localizedCaseInsensitiveContains("Exception:") else { return nil }
        message = reason.trimmingCharacters(in: .whitespacesAndNewlines)
        if message.isEmpty { return nil }
    }
}

public enum AuthorProofChange: Sendable {
    case upload(AuthorProofFile)
    case remove
}

public extension APIClient {
    func updateAuthorProof(postId: String, change: AuthorProofChange, expectedEpoch: UInt64) async throws {
        let path = Endpoint.authorProof(postId: postId).path
        let endpoint = switch change {
        case let .upload(file):
            Endpoint(
                .POST, path: path,
                body: ["contentBase64": file.data.base64EncodedString()],
                bodyKeyEncodingStrategy: .useDefaultKeys
            )
        case .remove: Endpoint(.DELETE, path: path)
        }
        try await ensureSessionBootstrap()
        let (data, response) = try await mutationData(
            for: buildRequest(endpoint), endpoint: endpoint, expectedEpoch: expectedEpoch
        )
        if let http = response as? HTTPURLResponse,
           let refusal = AuthorProofRefusal(status: http.statusCode, data: data, decoder: decoder) {
            throw refusal
        }
        try validate(response: response, data: data)
        guard let http = response as? HTTPURLResponse, http.statusCode == 204 else {
            throw URLError(.badServerResponse)
        }
    }
}
