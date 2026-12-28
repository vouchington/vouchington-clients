import Foundation
#if os(Android)
    import SkipFuse
#endif

enum AndroidAvatarError: Error {
    case tooLarge, unsupported, invalid, blocked
}

struct AndroidAvatarSelection {
    let bytes: Data
    let contentType: String
    let preview: Data?

    static func pick() async throws -> Self? {
        #if os(Android)
            let id = UUID().uuidString
            let _: Void = try D.voucha.android.AvatarPickerBridge.INSTANCE().prepare(id)
            defer { let _: Void? = try? D.voucha.android.AvatarPickerBridge.INSTANCE().finish(id) }
            return try await withTaskCancellationHandler {
                try Task.checkCancellation()
                return try await Task.detached {
                    let bridge = try D.voucha.android.AvatarPickerBridge.INSTANCE()
                    let response: String = try bridge.pick(id) ?? ""
                    return try decode(response) { offset in
                        try bridge.readChunk(id, String(offset)) ?? ""
                    }
                }.value
            } onCancel: {
                let _: Void? = try? D.voucha.android.AvatarPickerBridge.INSTANCE().cancel(id)
            }
        #else
            throw AndroidAvatarError.unsupported
        #endif
    }

    static func decode(_ response: String, readChunk: (Int) throws -> String) throws -> Self? {
        guard let metadata = try JSONSerialization.jsonObject(with: Data(response.utf8)) as? [String: Any],
              let status = metadata["status"] as? String else { throw AndroidAvatarError.invalid }
        switch status {
        case "cancelled": return nil
        case "tooLarge": throw AndroidAvatarError.tooLarge
        case "unsupported": throw AndroidAvatarError.unsupported
        case "selected": break
        default: throw AndroidAvatarError.invalid
        }
        guard let type = metadata["contentType"] as? String, [
            "image/avif", "image/gif", "image/heic", "image/heif", "image/jpeg",
            "image/jpg", "image/png", "image/tiff", "image/webp"
        ].contains(type) else { throw AndroidAvatarError.unsupported }
        guard let length = metadata["length"] as? Int, length > 0 else { throw AndroidAvatarError.invalid }
        guard length <= 50 * 1_024 * 1_024 else { throw AndroidAvatarError.tooLarge }

        let chunkLimit = 256 * 1_024
        let bytes = try readBytes(length: length, chunkLimit: chunkLimit, readChunk: readChunk)
        let preview = (metadata["preview"] as? String).flatMap { Data(base64Encoded: $0) }
        return Self(bytes: bytes, contentType: type, preview: preview.flatMap {
            (1 ... chunkLimit).contains($0.count) ? $0 : nil
        })
    }

    private static func readBytes(length: Int, chunkLimit: Int, readChunk: (Int) throws -> String) throws -> Data {
        var bytes = Data(capacity: length)
        while bytes.count < length {
            guard let chunk = try Data(base64Encoded: readChunk(bytes.count)),
                  chunk.count == min(chunkLimit, length - bytes.count)
            else { throw AndroidAvatarError.invalid }
            bytes.append(chunk)
        }
        return bytes
    }
}
