import AVKit
import SwiftUI
import VouchaLocalization

/// Plays one server-authorized `mp4_url`. The player item is created only once the view appears,
/// which happens after the user taps play.
struct DirectVideoPlayer: View {
    @Environment(\.firstDirectVideoPlay) private var firstPlay
    @State private var session: DirectVideoSession
    @Environment(\.locale) private var locale

    init(url: URL, onFailure: @escaping @MainActor () -> Void) {
        _session = State(initialValue: DirectVideoSession(url: url, onFailure: onFailure))
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            VideoPlayer(player: session.player)
                .onAppear { session.start(onFirstPlay: firstPlay) }
                .onDisappear { session.stop() }
            Button(UiMessages.string(
                session.isPlaying ? .nativeSwiftCommonPauseVideo : .nativeSwiftCommonPlayVideo,
                locale: locale
            )) {
                session.togglePlayback()
            }
        }
    }
}

@Observable
@MainActor
final class DirectVideoSession {
    private(set) var isPlaying = false
    let player = AVPlayer()
    private let url: URL
    private let onFailure: @MainActor () -> Void
    private var statusObservation: NSKeyValueObservation?
    private var controlObservation: NSKeyValueObservation?
    private var failureObserver: NSObjectProtocol?
    private var endObserver: NSObjectProtocol?
    /// Where the player stopped when the item finished. `play()` does nothing from there.
    private var endTime: CMTime?
    private let seekToStart: @MainActor (AVPlayer) -> Void

    init(
        url: URL,
        seekToStart: @escaping @MainActor (AVPlayer) -> Void = { $0.seek(to: .zero) },
        onFailure: @escaping @MainActor () -> Void
    ) {
        self.url = url
        self.seekToStart = seekToStart
        self.onFailure = onFailure
    }

    private var firstPlay: (@MainActor () -> Void)?

    func start(onFirstPlay: (@MainActor () -> Void)? = nil) {
        stop()
        firstPlay = onFirstPlay
        let item = AVPlayerItem(url: url)
        statusObservation = item.observe(\.status) { [weak self] item, _ in
            guard item.status == .failed else { return }
            Task { @MainActor [weak self] in self?.onFailure() }
        }
        failureObserver = NotificationCenter.default.addObserver(
            forName: .AVPlayerItemFailedToPlayToEndTime,
            object: item,
            queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated { self?.onFailure() }
        }
        endObserver = NotificationCenter.default.addObserver(
            forName: .AVPlayerItemDidPlayToEndTime,
            object: item,
            queue: .main
        ) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self else { return }
                self.endTime = self.player.currentTime()
                self.isPlaying = false
            }
        }
        player.replaceCurrentItem(with: item)
        // The player's own controls can pause too, so the button label follows the player.
        controlObservation = player.observe(\.timeControlStatus, options: [.new]) { [weak self, weak item] _, change in
            guard let status = change.newValue else { return }
            Task { @MainActor [weak self, weak item] in
                guard let item else { return }
                self?.playbackChanged(status, item: item)
            }
        }
        player.play()
        isPlaying = true
    }

    func playbackChanged(_ status: AVPlayer.TimeControlStatus, item: AVPlayerItem) {
        guard player.currentItem === item else { return }
        isPlaying = status != .paused
        guard status == .playing else { return }
        let callback = firstPlay
        firstPlay = nil
        callback?()
    }

    func togglePlayback() {
        if isPlaying {
            player.pause()
        } else {
            // The player's own controls may have moved back since the end; keep that position.
            if let endTime, player.currentTime() >= endTime {
                seekToStart(player)
            }
            endTime = nil
            player.play()
        }
        isPlaying.toggle()
    }

    func stop() {
        firstPlay = nil
        statusObservation?.invalidate()
        statusObservation = nil
        controlObservation?.invalidate()
        controlObservation = nil
        isPlaying = false
        if let failureObserver {
            NotificationCenter.default.removeObserver(failureObserver)
        }
        failureObserver = nil
        if let endObserver {
            NotificationCenter.default.removeObserver(endObserver)
        }
        endObserver = nil
        endTime = nil
        player.pause()
        player.replaceCurrentItem(with: nil)
    }
}
