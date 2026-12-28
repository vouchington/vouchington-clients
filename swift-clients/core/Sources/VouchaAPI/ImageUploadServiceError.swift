import Foundation

public enum ImageUploadServiceError: LocalizedError, Sendable {
    case timeout(imageId: String)
    case uploadFailed(statusCode: Int)
    case invalidUploadURL

    public var errorDescription: String? {
        switch self {
        case .timeout:
            "Image upload timed out."
        case let .uploadFailed(statusCode):
            statusCode == 0
                ? "Image upload failed."
                : "Image upload failed with status code \(statusCode)."
        case .invalidUploadURL:
            "Invalid image upload URL."
        }
    }
}
