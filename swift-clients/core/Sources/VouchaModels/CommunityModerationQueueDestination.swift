import Foundation

/// Where a waiting link post points.
public struct CommunityModerationQueueDestination: Equatable, Sendable {
    public let text: String
    /// `nil` when the address is not one the app opens. It is still shown.
    public let url: URL?
}

public extension CommunityModerationQueueEntry {
    /// Comes from the same entry as `reviewVersion`, so it belongs to the version that is approved.
    var linkDestination: CommunityModerationQueueDestination? {
        guard let text = linkUrl?.trimmingCharacters(in: .whitespacesAndNewlines), !text.isEmpty
        else { return nil }
        let url = URL(string: text).flatMap { UrlEmbed.isAllowedSourceURL($0) ? $0 : nil }
        return CommunityModerationQueueDestination(text: text, url: url)
    }
}
