import SwiftUI
import VouchaLocalization
import VouchaModels

/// Which media URL failed to play, and whether the player is on screen.
@Observable
@MainActor
final class ProviderEmbedPlaybackState {
    var isPresented = false
    private(set) var failedMediaURL: URL?

    func fail(_ mediaURL: URL) {
        failedMediaURL = mediaURL
        isPresented = false
    }
}

struct ProviderEmbedPlayerSheet: ViewModifier {
    let isPresented: Binding<Bool>
    let playback: UrlEmbedPlayback
    let onFailure: @MainActor () -> Void

    var popupBuilder: () -> AnyView {
        { AnyView(ProviderEmbedPlayer(playback: playback, onFailure: onFailure).frame(minHeight: 200)) }
    }

    func body(content: Content) -> some View {
        content.sheet(isPresented: isPresented, content: popupBuilder)
    }
}

private struct ProviderEmbedPlayer: View {
    let playback: UrlEmbedPlayback
    let onFailure: @MainActor () -> Void
    @Environment(\.locale) private var locale

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            switch playback.kind {
            case .providerPlayer:
                ProviderEmbedWebView(url: playback.mediaURL)
                    .frame(minHeight: 200)
                    .accessibilityIdentifier("provider-embed-player")
            case .directVideo:
                DirectVideoPlayer(url: playback.mediaURL, onFailure: onFailure)
                    .frame(minHeight: 200)
                    .accessibilityIdentifier("direct-video-player")
            }
            Link(destination: playback.sourceURL) {
                Label(
                    UiMessages.string(.nativeSwiftPodcastPlaybackOpenSource, locale: locale),
                    systemImage: "arrow.up.right.square"
                )
            }
        }
    }
}
