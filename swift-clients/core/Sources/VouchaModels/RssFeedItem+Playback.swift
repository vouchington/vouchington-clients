import Foundation

public enum RssFeedItemPlaybackKind: Sendable, Equatable {
    case audio(url: String)
    case externalAudio(url: String?)
    case embedOnlyVideo(platform: String?, videoID: String?)
    case unavailable
}

public extension RssFeedItem {
    func applyingEmbed(_ embed: UrlEmbed?) -> RssFeedItem {
        var copy = self
        copy.embed = embed
        return copy
    }

    var durationSeconds: Int? {
        guard var seconds = embed?.durationSeconds else { return mediaContent?.duration }
        guard seconds >= 0, seconds <= Decimal(Int.max) else { return nil }
        var whole = Decimal()
        NSDecimalRound(&whole, &seconds, 0, .down)
        return Int(exactly: NSDecimalNumber(decimal: whole))
    }

    var sourceTitle: String? {
        normalizedNonEmpty(rssFeed?.title)
    }

    var primaryMediaURLString: String? {
        normalizedNonEmpty(embed?.enclosureUrl) ?? mediaContent?.url
    }

    var externalURLString: String? {
        normalizedNonEmpty(url?.url)
    }

    var displayThumbnailURLString: String? {
        thumbnailURL ?? rssFeed?.podcastShow?.coverArtUrl
    }

    var normalizedMediaType: String? {
        normalizedNonEmpty(embed?.mediaType ?? mediaType)?.lowercased()
    }

    var playbackKind: RssFeedItemPlaybackKind {
        let kind = normalizedMediaType
        let directURL = primaryMediaURLString
        let externalVideoID = normalizedNonEmpty(embed?.videoId)
        let externalVideoPlatform = normalizedNonEmpty(embed?.videoPlatform ?? videoPlatform)
        let enclosureMIMEType = normalizedMIMEType(embed?.enclosureType)
        let isAudioMedia = isAudioMediaType(kind) || isAudioMediaType(enclosureMIMEType)
        if isAudioMedia {
            if let directURL {
                return .audio(url: directURL)
            }
            return .externalAudio(url: externalURLString)
        }
        // Video plays only from the server-resolved URL embed (`UrlEmbed.approvedPlayback`),
        // never from the item's enclosure, media content or link.
        if isVideoMediaType(kind) || externalVideoID != nil || externalVideoPlatform != nil
            || enclosureMIMEType?.hasPrefix("video/") == true {
            return .embedOnlyVideo(platform: externalVideoPlatform, videoID: externalVideoID)
        }
        return .unavailable
    }

    var hasPlayableMedia: Bool {
        switch playbackKind {
        case .audio:
            true
        case .externalAudio, .embedOnlyVideo, .unavailable:
            false
        }
    }

    func replacingThumbnailURL(_ newThumbnailURL: String?) -> RssFeedItem {
        var copy = self
        copy.thumbnailURL = newThumbnailURL ?? thumbnailURL
        return copy
    }

    private func normalizedNonEmpty(_ value: String?) -> String? {
        guard let trimmed = value?.trimmingCharacters(in: .whitespacesAndNewlines), !trimmed.isEmpty else {
            return nil
        }
        return trimmed
    }

    private func normalizedMIMEType(_ value: String?) -> String? {
        normalizedNonEmpty(value)?.lowercased()
    }

    private func isAudioMediaType(_ value: String?) -> Bool {
        guard let normalized = normalizedMIMEType(value) else {
            return false
        }
        return normalized == "audio" || normalized.hasPrefix("audio/")
    }

    private func isVideoMediaType(_ value: String?) -> Bool {
        guard let normalized = normalizedMIMEType(value) else {
            return false
        }
        return normalized == "video" || normalized.hasPrefix("video/")
    }
}
