import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

@MainActor
@Observable
final class CommunityNewsBookmark {
    let session: ListFollowSession
    let id: String
    let kind: CommunityListType
    private(set) var active: Bool?
    private(set) var busy = false
    private(set) var failed = false

    init(client: APIClient, viewer: String, id: String, kind: CommunityListType) {
        session = ListFollowSession(client: client, viewerId: viewer)
        self.id = id
        self.kind = kind
    }

    private var predicate: String {
        kind == .follow ? "proxy_follow" : "proxy_mute"
    }

    var title: UiMessageKey {
        switch (kind, active == true) {
        case (.follow, false): .extractedCommunitiesCommunityProxyBookmarkButtonVirtuallyFollow724e5f77
        case (.follow, true): .extractedCommunitiesCommunityProxyBookmarkButtonVirtuallyFollowing1b649994
        case (.mute, false): .extractedCommunitiesCommunityProxyBookmarkButtonVirtuallyMute430f0cea
        case (.mute, true): .extractedCommunitiesCommunityProxyBookmarkButtonVirtuallyMutingE4a9fdad
        }
    }

    func load() async {
        guard !busy, session.isCurrent else { return }
        busy = true
        failed = false
        active = nil
        defer { busy = false }
        do {
            guard try await session.verify() else { return }
            let status: EntityBookmarksResponse = try await session.client.send(
                .bookmarks(entityType: "community", entityId: id), expectedSessionEpoch: session.epoch
            )
            guard session.isCurrent, !Task.isCancelled else { return }
            active = status.bookmarks[predicate] == true
        } catch {
            failed = session.isCurrent && !Task.isCancelled
        }
    }

    func toggle() async {
        guard !busy, session.isCurrent, let active else { return }
        busy = true
        defer { busy = false }
        do {
            guard try await session.verify() else {
                self.active = nil
                return
            }
            let endpoint: Endpoint = active
                ? .unbookmark(entityType: "community", entityId: id, predicate: predicate)
                : .bookmark(entityType: "community", entityId: id, predicate: predicate)
            let _: EmptyResponse = try await session.client.send(endpoint, expectedSessionEpoch: session.epoch)
            guard session.isCurrent else { return }
            self.active = !active
        } catch {
            // A lost response may have committed. Read the bookmark again before another write.
            self.active = nil
            failed = session.isCurrent
        }
    }
}

struct CommunityNewsButton: View {
    @Environment(\.locale) private var locale
    @State var model: CommunityNewsBookmark

    var body: some View {
        VStack {
            if model.session.isCurrent {
                if model.active != nil {
                    Button(UiMessages.string(model.title, locale: locale)) {
                        Task { await model.toggle() }
                    }
                    .accessibilityIdentifier("community-news-bookmark")
                } else if model.failed {
                    Text(UiMessages.string(.nativeSwiftCommunityStatusActionFailed, locale: locale))
                    Button(UiMessages.string(.nativeCommonRetry, locale: locale)) {
                        Task { await model.load() }
                    }
                }
            }
        }
        .buttonStyle(.bordered)
        .disabled(model.busy)
        .task { await model.load() }
    }
}
