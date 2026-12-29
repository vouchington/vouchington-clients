import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
import VouchaModels

extension EnvironmentValues {
    @Entry
    var readerQueue: ProductEventQueue?
}

enum ReaderLinkActivity {
    case article(String)
    case post(String, UrlEmbed)
    case references(ProductEvent.Page, String)

    @MainActor
    func opener(queue: ProductEventQueue?, forwarding openURL: OpenURLAction) -> OpenURLAction {
        OpenURLAction { url in
            if let queue, let origin = queue.client?.baseURL {
                queue.enqueue(event(for: url, origin: origin))
            }
            openURL(url)
            return .handled
        }
    }

    var firstPlay: ProductEvent? {
        switch self {
        case let .article(id): ProductEvent(playing: .rssFeedItem, id: id)
        case let .post(id, _): ProductEvent(playing: .post, id: id)
        case .references: nil
        }
    }

    func event(for url: URL, origin: URL) -> ProductEvent? {
        guard let scheme = url.scheme?.lowercased(), ["http", "https"].contains(scheme),
              let host = url.host?.lowercased(), !host.isEmpty, host != origin.host?.lowercased(),
              host != URL(string: AppConfig.defaultAPIBaseURL)?.host else { return nil }
        switch self {
        case let .article(id):
            return ProductEvent(click: .article(itemId: id))
        case let .post(id, embed):
            guard embed.mediaType == "article", let itemId = embed.rssFeedItemId else { return nil }
            return ProductEvent(click: .source(postId: id, itemId: itemId))
        case let .references(page, id):
            // Only the generated HackerNewsReferencesView links are observed.
            guard host == "news.ycombinator.com", url.path == "/item", let query = url.query,
                  query.hasPrefix("id="), let reference = Int(query.dropFirst(3)), query == "id=\(reference)" else {
                return nil
            }
            return ProductEvent(click: .hackerNews(page: page, id: id, reference: reference))
        }
    }
}

struct ReaderLinkObserver: ViewModifier {
    @Environment(\.openURL)
    private var openURL
    @Environment(\.readerQueue)
    private var queue
    let activity: ReaderLinkActivity

    func body(content: Content) -> some View {
        let event = activity.firstPlay
        let destination = queue
        let epoch = destination?.client?.sessionEpoch
        content.environment(\.openURL, activity.opener(queue: queue, forwarding: openURL))
            .environment(\.firstDirectVideoPlay) {
                guard destination?.client?.sessionEpoch == epoch else { return }
                destination?.enqueue(event)
            }
    }
}

@MainActor
final class ReaderEventQueues {
    private var queue: ProductEventQueue?
    private var epoch: UInt64?

    func resolve(client: APIClient?) -> ProductEventQueue? {
        if queue?.client !== client || epoch != client?.sessionEpoch {
            queue?.invalidate()
            epoch = client?.sessionEpoch
            queue = client.map { ProductEventQueue(client: $0) }
        }
        return queue
    }
}

private struct ReaderActivityScope: ViewModifier {
    @State
    private var queues = ReaderEventQueues()
    let client: APIClient?

    func body(content: Content) -> some View {
        content.environment(\.readerQueue, queues.resolve(client: client))
    }
}

extension View {
    func readerLink(_ activity: ReaderLinkActivity) -> some View {
        modifier(ReaderLinkObserver(activity: activity))
    }

    func readerActivity(client: APIClient?) -> some View {
        modifier(ReaderActivityScope(client: client))
    }
}
