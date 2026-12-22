import Foundation

/// Identifies one position report: the player that made it and its order within that player.
public struct PodcastPlaybackReport: Sendable {
    public let playbackSessionId: UUID
    public let sequence: Int
}

/// Held in memory by one player. The server ignores a report whose sequence is not newer than the
/// last saved one from the same session, so take the report together with the position it describes.
public struct PodcastPlaybackSession: Sendable {
    private let id = UUID()
    private var lastSequence = 0

    public init() {}

    public mutating func nextReport() -> PodcastPlaybackReport {
        lastSequence += 1
        return PodcastPlaybackReport(playbackSessionId: id, sequence: lastSequence)
    }
}
