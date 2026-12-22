import Foundation

/// A click-to-play source authorized for one embed, with the outbound link to fall back to.
public struct UrlEmbedPlayback: Hashable, Sendable {
    public enum Kind: Hashable, Sendable {
        case providerPlayer
        case directVideo
    }

    public let kind: Kind
    public let mediaURL: URL
    public let sourceURL: URL
}

public extension UrlEmbed {
    /// An authorized provider player wins over `mp4_url`. No other field can become a player.
    var approvedPlayback: UrlEmbedPlayback? {
        guard let sourceURL = validatedSourceURL else { return nil }
        if let playerURL = playableProviderURL {
            return UrlEmbedPlayback(kind: .providerPlayer, mediaURL: playerURL, sourceURL: sourceURL)
        }
        if let videoURL = playableDirectVideoURL {
            return UrlEmbedPlayback(kind: .directVideo, mediaURL: videoURL, sourceURL: sourceURL)
        }
        return nil
    }

    var playableProviderURL: URL? {
        guard let playerUrl, let url = URL(string: playerUrl), Self.isAllowedProviderURL(url) else { return nil }
        return url
    }

    var playableDirectVideoURL: URL? {
        guard let mp4Url, let url = URL(string: mp4Url), url.absoluteString == mp4Url,
              Self.isAllowedDirectVideoURL(url)
        else { return nil }
        return url
    }

    static func isAllowedProviderURL(_ url: URL) -> Bool {
        guard let authority = rawAuthority(of: url),
              url.scheme == "https",
              url.user == nil, url.password == nil, url.port == nil,
              url.host == authority
        else { return false }
        switch authority {
        case "www.youtube-nocookie.com": return url.path.hasPrefix("/embed/")
        case "player.vimeo.com": return url.path.hasPrefix("/video/")
        case "video.blender.org": return isApprovedPeerTubePlayer(url)
        default: return false
        }
    }

    /// Mirrors the web client's reviewed direct-video origins.
    static func isAllowedDirectVideoURL(_ url: URL) -> Bool {
        let origins = ["https://cdn.twit.tv/", "https://twit.cachefly.net/"]
        return origins.contains { url.absoluteString.hasPrefix($0) }
            && url.path.hasSuffix(".mp4")
            && !url.pathComponents.contains { $0 == "." || $0 == ".." }
    }

    /// PeerTube players are accepted only in the exact form the server rebuilds, with P2P off.
    private static func isApprovedPeerTubePlayer(_ url: URL) -> Bool {
        let shortID = "[1-9A-HJ-NP-Za-km-z]{22}"
        let uuid = "[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}"
        let pattern = "^https://video\\.blender\\.org/videos/embed/(?:\(shortID)|\(uuid))\\?p2p=0$"
        return url.absoluteString.range(of: pattern, options: .regularExpression) != nil
    }
}
