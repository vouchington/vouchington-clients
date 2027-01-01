import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

@Observable
@MainActor
final class PublicListFollow {
    let session: ListFollowSession
    let id: String
    private(set) var following: Bool?
    private(set) var busy = false
    private(set) var failed = false

    private let onChange: (Bool) -> Void

    init(session: ListFollowSession, id: String, onChange: @escaping (Bool) -> Void = { _ in }) {
        self.onChange = onChange
        self.session = session
        self.id = id
    }

    func load() async {
        guard !busy else { return }
        busy = true
        failed = false
        following = nil
        defer { busy = false }
        do {
            guard try await session.verify() else { return }
            let response: ListResponse = try await session.client.send(
                .list(listId: id), expectedSessionEpoch: session.epoch
            )
            let list = response.list
            guard list.id == id, list.ownerUserId != session.viewerId,
                  list.visibility == .public, list.removedAt == nil else { return }
            let status: EntityBookmarksResponse = try await session.client.send(
                .bookmarks(entityType: "list", entityId: id), expectedSessionEpoch: session.epoch
            )
            guard session.isCurrent, !Task.isCancelled else { return }
            following = status.bookmarks["follow"] == true
        } catch {
            failed = session.isCurrent && !Task.isCancelled
        }
    }

    func toggle() async {
        guard let following, session.isCurrent, !busy else { return }
        busy = true
        failed = false
        defer { busy = false }
        do {
            try await session.setFollowing(!following, id: id)
            self.following = !following
            onChange(!following)
        } catch {
            self.following = nil
            failed = session.isCurrent && !Task.isCancelled
        }
    }
}

struct PublicListFollowButton: View {
    @Environment(\.locale)
    private var locale
    let model: PublicListFollow

    var body: some View {
        if model.session.isCurrent {
            if let following = model.following {
                Button(UiMessages.string(
                    following ? .nativeSwiftHouseholdsBookmarksUnfollow : .nativeSwiftDesignSystemFollow,
                    locale: locale
                )) {
                    Task { await model.toggle() }
                }
                .disabled(model.busy)
            } else if model.failed {
                Button(UiMessages.string(.nativeSwiftCommonTryAgain, locale: locale)) {
                    Task { await model.load() }
                }
            }
        }
    }
}
