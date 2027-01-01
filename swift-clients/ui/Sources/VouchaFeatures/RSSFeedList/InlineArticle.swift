import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

struct InlineArticle: View {
    @Environment(\.locale)
    private var locale
    @AccessibilityFocusState
    private var focused: Bool
    @State
    private var previous: CGFloat?
    let id: String
    let html: String?
    let summary: String?
    let reader: InlineNewsReader?
    let scroll: InlineScrollIntent

    var body: some View {
        VStack(alignment: .leading) {
            NativeHtmlContent(html: html, fallback: summary)
            if let reader, reader.enabled {
                if reader.read.contains(id) {
                    Button(UiMessages.string(.sharedReadBookmarkMarkUnread, locale: locale)) {
                        Task {
                            await reader.markUnread(id)
                            if !reader.read.contains(id) { focused = true }
                        }
                    }
                    .buttonStyle(.bordered)
                    .disabled(reader.saving.contains(id))
                }
                if let refusal = reader.refusals[id] {
                    ArticleReadWarning(feedback: refusal, locale: locale)
                } else if reader.failed.contains(id) {
                    Text(UiMessages.string(.extractedMyFediverseFollowingSaveFailed, locale: locale))
                }
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityFocused($focused)
        .onGeometryChange(for: CGPoint?.self) { proxy in
            guard let viewport = proxy.bounds(of: .scrollView(axis: .vertical)) else { return nil }
            return CGPoint(x: viewport.height, y: proxy.size.height - viewport.minY)
        } action: { geometry in
            defer { previous = geometry?.y }
            guard let geometry, let previous, scroll.passed(from: previous, to: geometry.y, height: geometry.x)
            else { return }
            passedEnd()
        }
    }

    func passedEnd() {
        guard let reader, reader.enabled else { return }
        if summary == nil {
            let body = NativeHtmlText.attributedText(html: html, locale: locale)
            guard body.characters.contains(where: { !$0.isWhitespace }) else { return }
        }
        reader.passed(id)
    }
}

@MainActor
final class InlineScrollIntent {
    private var lastMovement: ContinuousClock.Instant?
    #if os(macOS)
        weak var feed: NSScrollView?
        private var keyboardOrigin: CGFloat?

        func keyPressed(in feed: NSScrollView) {
            moved()
            keyboardOrigin = feed.contentView.bounds.minY
        }
    #endif

    func moved() {
        #if os(macOS)
            keyboardOrigin = nil
        #endif
        lastMovement = .now
    }

    func continueMovement() {
        if let lastMovement, lastMovement.duration(to: .now) < .milliseconds(800) { moved() }
    }

    func passed(from start: CGFloat, to end: CGFloat, height: CGFloat) -> Bool {
        guard let lastMovement, lastMovement.duration(to: .now) < .milliseconds(800) else { return false }
        #if os(macOS)
            if let keyboardOrigin {
                guard let feed, feed.window != nil, feed.contentView.bounds.minY != keyboardOrigin else { return false }
            }
        #endif
        return start > 0 && start <= height && end <= 0 && start - end <= 1.5 * height
    }
}

extension RSSFeedListView {
    @ViewBuilder
    func trackingInlineScroll(_ content: some View) -> some View {
        if !viewModel.inlineMode {
            content
        } else if #available(iOS 18.0, macOS 15.0, *) {
            content.onScrollPhaseChange { _, phase in
                if phase == .interacting || phase == .decelerating { scroll.moved() }
            }
            .onScrollGeometryChange(for: CGFloat.self) { $0.contentOffset.y } action: { old, new in
                if new > old { scroll.continueMovement() }
            }
        } else {
            #if os(macOS)
                content.background(InlineWheelInput(scroll: scroll))
            #else
                content.simultaneousGesture(DragGesture().onChanged { event in
                    if event.translation.height < 0 { scroll.moved() }
                })
            #endif
        }
    }
}

#if os(macOS)
    /// macOS 14 does not deliver mouse-wheel or trackpad scrolls as drag gestures.
    struct InlineWheelInput: NSViewRepresentable {
        let scroll: InlineScrollIntent

        func makeNSView(context _: Context) -> Region {
            Region()
        }

        func updateNSView(_ view: Region, context _: Context) {
            view.scroll = scroll
        }

        final class Region: NSView {
            var scroll: InlineScrollIntent?
            private var monitor: Any?

            override func viewDidMoveToWindow() {
                super.viewDidMoveToWindow()
                if let monitor {
                    NSEvent.removeMonitor(monitor)
                    self.monitor = nil
                }
                NotificationCenter.default.removeObserver(
                    self,
                    name: NSScrollView.didLiveScrollNotification,
                    object: nil
                )
                guard window != nil else { return }
                NotificationCenter.default.addObserver(
                    self, selector: #selector(liveScroll), name: NSScrollView.didLiveScrollNotification, object: nil
                )
                monitor = NSEvent.addLocalMonitorForEvents(matching: [.scrollWheel, .keyDown]) { [weak self] event in
                    if event.type == .keyDown {
                        self?.recordKey(event)
                    } else {
                        self?.record(window: event.window, point: event.locationInWindow, delta: event.scrollingDeltaY)
                    }
                    return event
                }
            }

            @objc
            private func liveScroll(_ note: Notification) {
                guard let feed = scroll?.feed, note.object as? NSScrollView === feed,
                      let window, feed.window === window, !isHiddenOrHasHiddenAncestor else { return }
                scroll?.moved()
            }

            func recordKey(_ event: NSEvent) {
                guard let window, event.window === window, !isHiddenOrHasHiddenAncestor,
                      let feed = scroll?.feed, feed.window === window,
                      let target = window.firstResponder as? NSView, target.isDescendant(of: feed),
                      !(target is NSText), !(target is NSButton),
                      event.modifierFlags.isDisjoint(with: [.control, .command, .shift]),
                      event.specialKey == .pageDown || event.specialKey == .downArrow ||
                      event.specialKey == .end || event.charactersIgnoringModifiers == " " else { return }
                scroll?.keyPressed(in: feed)
            }

            func record(window source: NSWindow?, point: CGPoint, delta: CGFloat) {
                guard let window, source === window, delta < 0, !isHiddenOrHasHiddenAncestor,
                      visibleRect.contains(convert(point, from: nil)) else { return }
                scroll?.moved()
            }
        }
    }
#endif
