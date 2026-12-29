import AVFoundation
import VouchaAPI
import VouchaAuth

extension PodcastPlaybackController {
    func observeFirstPlay(_ source: AVPlayerItem, episode: String) {
        firstPlayObservation?.invalidate()
        firstPlayObservation = nil
        firstPlayQueue = nil
        guard sessionManager.isSignedIn, !client.globalPrivacyControlEnabled,
              ProductEvent(playing: .rssFeedItem, id: episode) != nil else { return }
        let queue = ProductEventQueue(client: client)
        firstPlayQueue = queue
        firstPlayEpoch = client.sessionEpoch
        firstPlayObservation = player.observe(
            \.timeControlStatus,
            options: [.new]
        ) { [weak self, weak source] _, change in
            guard let status = change.newValue else { return }
            Task { @MainActor [weak self, weak source] in
                guard let self, let source else { return }
                playbackChanged(status, source: source, episode: episode, queue: queue)
            }
        }
    }

    func playbackChanged(
        _ status: AVPlayer.TimeControlStatus, source: AVPlayerItem, episode: String, queue: ProductEventQueue
    ) {
        guard status == .playing, player.currentItem === source,
              firstPlayQueue === queue, firstPlayObservation != nil else { return }
        firstPlayObservation?.invalidate()
        firstPlayObservation = nil
        guard sessionManager.isSignedIn, firstPlayEpoch == client.sessionEpoch else { return }
        queue.enqueue(ProductEvent(playing: .rssFeedItem, id: episode))
    }
}
