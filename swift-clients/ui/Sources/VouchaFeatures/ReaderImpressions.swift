import SwiftUI
import VouchaAPI

@MainActor
final class ReaderImpressions {
    private var current: ReadingSession?

    func session(
        list: ProductEvent.ReadingList?, query: [String?], queue: ProductEventQueue?
    ) -> ReadingSession? {
        guard let list, let queue, let client = queue.client, !client.globalPrivacyControlEnabled else {
            current?.active = false
            current = nil
            return nil
        }
        if let current, current.list == list, current.query == query, current.queue === queue {
            return current
        }
        current?.active = false
        let session = ReadingSession(list: list, query: query, queue: queue)
        current = session
        return session
    }
}

@MainActor
final class ReadingSession {
    let list: ProductEvent.ReadingList
    let query: [String?]
    let queue: ProductEventQueue
    fileprivate var active = true
    private var seen: Set<String> = []

    fileprivate init(list: ProductEvent.ReadingList, query: [String?], queue: ProductEventQueue) {
        self.list = list
        self.query = query
        self.queue = queue
    }

    func record(id: String, position: Int) {
        guard active, !seen.contains(id),
              let event = ProductEvent(impression: list, itemId: id, position: position) else { return }
        seen.insert(id)
        queue.enqueue(event)
    }
}

private extension EnvironmentValues {
    @Entry var readingSession: ReadingSession?
    @Entry var readerViewport: CGRect?
}

private struct ImpressionList: ViewModifier {
    @State private var impressions = ReaderImpressions()
    @Environment(\.readerQueue) private var queue
    let list: ProductEvent.ReadingList?
    let query: [String?]

    func body(content: Content) -> some View {
        content.environment(\.readingSession, impressions.session(list: list, query: query, queue: queue))
    }
}

/// A native List can host its cells outside SwiftUI's scroll coordinate space.
private struct ReaderViewport: ViewModifier {
    @State private var viewport: CGRect?

    func body(content: Content) -> some View {
        content
            .environment(\.readerViewport, viewport)
            .onGeometryChange(for: CGRect.self) { $0.frame(in: .global) } action: { viewport = $0 }
    }
}

struct VisibleReaderItem: Equatable {
    let identity: ObjectIdentifier
    let id: String
    let position: Int

    func visible(in viewport: CGRect?, size: CGSize) -> Self? {
        guard let viewport else { return nil }
        let intersection = viewport.intersection(CGRect(origin: .zero, size: size))
        return intersection.isEmpty ? nil : self
    }
}

private struct ImpressionRow: ViewModifier {
    @Environment(\.readingSession) private var session
    @Environment(\.readerViewport) private var viewport
    let id: String
    let position: Int

    func body(content: Content) -> some View {
        if let session {
            let row = VisibleReaderItem(identity: ObjectIdentifier(session), id: id, position: position)
            content.onGeometryChange(for: VisibleReaderItem?.self) { proxy in
                let origin = proxy.frame(in: .global).origin
                let bounds = proxy.bounds(of: .scrollView(axis: .vertical))
                    ?? viewport?.offsetBy(dx: -origin.x, dy: -origin.y)
                return row.visible(in: bounds, size: proxy.size)
            } action: { visible in
                if let visible, visible.identity == ObjectIdentifier(session) {
                    session.record(id: visible.id, position: visible.position)
                }
            }
        } else {
            content
        }
    }
}

extension View {
    func readerViewport() -> some View {
        modifier(ReaderViewport())
    }

    func trackingImpressions(_ list: ProductEvent.ReadingList?, query: [String?] = []) -> some View {
        modifier(ImpressionList(list: list, query: query))
    }

    func readerItem(_ id: String, position: Int) -> some View {
        modifier(ImpressionRow(id: id, position: position))
    }
}
