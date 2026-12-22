import SwiftUI
import VouchaLocalization
import VouchaModels
import WebKit

/// Click-to-play for a server-approved provider player (the sole native embedded-web exception:
/// YouTube nocookie, Vimeo and approved PeerTube) or, without one, the embed's `mp4_url`.
public struct ProviderEmbedPreview: View {
    public let embed: UrlEmbed
    @State private var state: ProviderEmbedPlaybackState
    @Environment(\.locale) private var locale
    @Environment(\.willStartEmbeddedPlayback) private var willStartEmbeddedPlayback

    public init(embed: UrlEmbed) {
        self.init(embed: embed, state: ProviderEmbedPlaybackState())
    }

    init(embed: UrlEmbed, state: ProviderEmbedPlaybackState) {
        self.embed = embed
        _state = State(initialValue: state)
    }

    public var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            if let thumbnailURL = embed.thumbnailUrl {
                AsyncImageView(urlString: thumbnailURL, contentMode: .fill)
                    .frame(maxWidth: .infinity)
                    .frame(height: 180)
                    .clipShape(RoundedRectangle(cornerRadius: Spacing.md))
            }
            if let provider = embed.previewProvider {
                Text(verbatim: UiMessages.string(.externalProvider(provider), locale: locale))
                    .font(Typography.caption)
                    .foregroundStyle(Colors.secondaryLabel)
            }
            if let title = embed.previewTitle {
                Text(verbatim: UiMessages.string(.userContent(title), locale: locale))
                    .font(Typography.headline)
            }
            if let description = embed.previewDescription {
                Text(verbatim: UiMessages.string(.userContent(description), locale: locale))
                    .font(Typography.body)
                    .foregroundStyle(Colors.secondaryLabel)
                    .lineLimit(3)
            }
            if let playback = embed.approvedPlayback, playback.mediaURL != state.failedMediaURL {
                Button(UiMessages.string(.nativeSwiftCommonPlayVideo, locale: locale)) {
                    willStartEmbeddedPlayback?()
                    state.isPresented = true
                }
                .modifier(ProviderEmbedPlayerSheet(
                    isPresented: Binding(get: { state.isPresented }, set: { state.isPresented = $0 }),
                    playback: playback,
                    onFailure: { state.fail(playback.mediaURL) }
                ))
            }
            if let sourceURL = embed.validatedSourceURL {
                Link(destination: sourceURL) {
                    Label(
                        UiMessages.string(.nativeSwiftPodcastPlaybackOpenSource, locale: locale),
                        systemImage: "arrow.up.right.square"
                    )
                }
            }
        }
    }
}

#if os(macOS)
    struct ProviderEmbedWebView: NSViewRepresentable {
        let url: URL

        func makeCoordinator() -> ProviderEmbedCoordinator {
            ProviderEmbedCoordinator()
        }

        func makeNSView(context: Context) -> WKWebView {
            context.coordinator.makeWebView()
        }

        func updateNSView(_ webView: WKWebView, context: Context) {
            context.coordinator.load(url, in: webView)
        }

        static func dismantleNSView(_ webView: WKWebView, coordinator: ProviderEmbedCoordinator) {
            coordinator.tearDown(webView)
        }
    }
#else
    struct ProviderEmbedWebView: UIViewRepresentable {
        let url: URL

        func makeCoordinator() -> ProviderEmbedCoordinator {
            ProviderEmbedCoordinator()
        }

        func makeUIView(context: Context) -> WKWebView {
            context.coordinator.makeWebView()
        }

        func updateUIView(_ webView: WKWebView, context: Context) {
            context.coordinator.load(url, in: webView)
        }

        static func dismantleUIView(_ webView: WKWebView, coordinator: ProviderEmbedCoordinator) {
            coordinator.tearDown(webView)
        }
    }
#endif

final class ProviderEmbedCoordinator: NSObject, WKNavigationDelegate, WKUIDelegate {
    private var loadedURL: URL?

    func makeWebView() -> WKWebView {
        let configuration = WKWebViewConfiguration()
        configuration.websiteDataStore = .nonPersistent()
        configuration.preferences.javaScriptCanOpenWindowsAutomatically = false
        let webView = WKWebView(frame: .zero, configuration: configuration)
        webView.navigationDelegate = self
        webView.uiDelegate = self
        return webView
    }

    func load(_ url: URL, in webView: WKWebView) {
        guard loadedURL != url, UrlEmbed.isAllowedProviderURL(url) else { return }
        loadedURL = url
        var request = URLRequest(url: url)
        let bundleID = Bundle.main.bundleIdentifier ?? "ai.voucha"
        request.setValue("https://\(bundleID)/", forHTTPHeaderField: "Referer")
        webView.load(request)
    }

    func tearDown(_ webView: WKWebView) {
        webView.stopLoading()
        webView.navigationDelegate = nil
        webView.uiDelegate = nil
        loadedURL = nil
    }

    func webView(
        _: WKWebView,
        decidePolicyFor action: WKNavigationAction,
        decisionHandler: @escaping (WKNavigationActionPolicy) -> Void
    ) {
        guard let url = action.request.url, UrlEmbed.isAllowedProviderURL(url) else {
            decisionHandler(.cancel)
            return
        }
        decisionHandler(.allow)
    }

    func webView(
        _: WKWebView,
        createWebViewWith _: WKWebViewConfiguration,
        for _: WKNavigationAction,
        windowFeatures _: WKWindowFeatures
    ) -> WKWebView? {
        nil
    }
}
