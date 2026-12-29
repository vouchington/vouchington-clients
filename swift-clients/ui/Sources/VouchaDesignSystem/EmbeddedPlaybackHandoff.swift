import SwiftUI

private struct WillStartEmbeddedPlaybackKey: EnvironmentKey {
    static let defaultValue: (@MainActor @Sendable () -> Void)? = nil
}

public extension EnvironmentValues {
    @Entry var firstDirectVideoPlay: (@MainActor @Sendable () -> Void)?

    /// Runs when the user starts an embedded video, so app-wide playback such as the podcast
    /// player can pause first instead of playing over it.
    var willStartEmbeddedPlayback: (@MainActor @Sendable () -> Void)? {
        get { self[WillStartEmbeddedPlaybackKey.self] }
        set { self[WillStartEmbeddedPlaybackKey.self] = newValue }
    }
}
