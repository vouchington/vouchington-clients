import AVKit
import SwiftUI
import VouchaLocalization

/// Plays one server-authorized `mp4_url`. The player item is created only once the view appears,
/// which happens after the user taps play.
struct DirectVideoPlayer: View {
    @State private var session: DirectVideoSession
    @Environment(\.locale) private var locale

    init(url: URL, onFailure: @escaping @MainActor () -> Void) {
        _session = State(initialValue: DirectVideoSession(url: url, onFailure: onFailure))
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            VideoPlayer(player: session.player)
                .onAppear { session.start() }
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

    init(url: URL, onFailure: @escaping @MainActor () -> Void) {
        self.url = url
        self.onFailure = onFailure
    }

    func start() {
        stop()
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
        player.replaceCurrentItem(with: item)
        // The player's own controls can pause too, so the button label follows the player.
        controlObservation = player.observe(\.timeControlStatus) { [weak self] player, _ in
            let playing = player.timeControlStatus != .paused
            Task { @MainActor [weak self] in self?.isPlaying = playing }
        }
        player.play()
        isPlaying = true
    }

    func togglePlayback() {
        if isPlaying {
            player.pause()
        } else {
            player.play()
        }
        isPlaying.toggle()
    }

    func stop() {
        statusObservation?.invalidate()
        statusObservation = nil
        controlObservation?.invalidate()
        controlObservation = nil
        isPlaying = false
        if let failureObserver {
            NotificationCenter.default.removeObserver(failureObserver)
        }
        failureObserver = nil
        player.pause()
        player.replaceCurrentItem(with: nil)
    }
}
