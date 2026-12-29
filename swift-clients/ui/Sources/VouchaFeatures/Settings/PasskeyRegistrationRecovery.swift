import CryptoKit
import Foundation
import VouchaAPI
import VouchaCore
import VouchaModels

/// Only the attempt identifier and an explicit refusal survive interruption.
/// An opaque account scope keeps credentials, names, cookies and proofs out of this file.
@MainActor
struct PasskeyRegistrationRecovery {
    struct Marker: Codable {
        let id: UUID
        var refused = false
    }

    private static var active: Set<UUID> = []
    private let file: URL

    init(origin: URL, accountID: String, directory: URL) {
        let scope = Data("\(origin.absoluteString)\n\(accountID)".utf8)
        let key = Data(SHA256.hash(data: scope)).base64EncodedString().replacingOccurrences(of: "/", with: "_")
        file = directory.appendingPathComponent("passkey-registration-\(key)")
    }

    var needsCheck: Bool {
        do { return try pending() != nil } catch { return true }
    }

    func pending() throws -> Marker? {
        do {
            let marker = try PropertyListDecoder().decode(Marker.self, from: Data(contentsOf: file))
            guard !Self.active.contains(marker.id) else { throw CancellationError() }
            return marker
        } catch CocoaError.fileReadNoSuchFile {
            return nil
        }
    }

    /// Record before handing off to the platform, including when the app exits during its prompt.
    func create(
        id: UUID, ceremony: @MainActor () async throws -> DecodedJSONObject
    ) async throws -> DecodedJSONObject {
        guard try pending() == nil else { throw CancellationError() }
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try save(Marker(id: id))
        Self.active.insert(id)
        do {
            return try await ceremony()
        } catch {
            Self.active.remove(id)
            // Task cancellation can beat a successful platform callback.
            if !Task.isCancelled, error is CancellationError || error is AccountConfirmationError {
                try clear(id)
            }
            throw error
        }
    }

    func finish(_ id: UUID, error: Error?) {
        guard Self.active.remove(id) != nil, let failure = error as? VouchaError else { return }
        switch failure {
        case .forbidden, .unauthorized, .notFound: break
        case let .api(status, _), let .apiMessage(status, _, _):
            guard (400 ... 499).contains(status), status != 408 else { return }
        default: return
        }
        // A failed update still leaves the original unknown-outcome marker.
        if let marker = try? pending(), marker.id == id {
            try? save(Marker(id: id, refused: true))
        }
    }

    func clear(_ id: UUID) throws {
        guard try pending()?.id == id else { throw CancellationError() }
        try FileManager.default.removeItem(at: file)
    }

    private func save(_ marker: Marker) throws {
        try PropertyListEncoder().encode(marker).write(to: file, options: .atomic)
    }
}
