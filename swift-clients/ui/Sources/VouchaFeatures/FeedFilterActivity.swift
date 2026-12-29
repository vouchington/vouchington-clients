import SwiftUI
import VouchaAPI

extension ContentType {
    var eventFeed: ProductEvent.Feed {
        switch self {
        case .news: .news
        case .video: .videos
        case .podcast: .episodes
        }
    }
}

extension Binding where Value: Equatable & Sendable {
    @MainActor
    func recordingFilter(
        _ filter: ProductEvent.Filter,
        feed: ProductEvent.Feed,
        queue: ProductEventQueue?,
        value: @escaping @Sendable (Value) -> String
    ) -> Binding<Value> {
        Binding(get: { wrappedValue }, set: { newValue in
            guard newValue != wrappedValue else { return }
            wrappedValue = newValue
            queue?.enqueue(ProductEvent(feed: feed, filter: filter, value: value(newValue)))
        })
    }
}
