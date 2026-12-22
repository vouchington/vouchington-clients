import Foundation

struct PodcastPositionWrite: Decodable {
    let playbackSessionId: UUID
    let sequence: Int
    let positionSeconds: Double
    let completed: Bool

    enum CodingKeys: String, CodingKey {
        case playbackSessionId = "playback_session_id"
        case sequence
        case positionSeconds = "position_seconds"
        case completed
    }
}
