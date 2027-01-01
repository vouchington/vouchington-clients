import VouchaAPI
import VouchaModels

public extension PostsListViewModel {
    var isLoading: Bool {
        pagination.isLoading
    }
}

@MainActor
public extension PostsListViewModel {
    func isSaved(postId: String) -> Bool {
        savedPostIds.contains(postId)
    }

    func isHidden(postId: String) -> Bool {
        hiddenPostIds.contains(postId)
    }

    func toggleSave(postId: String) async {
        await toggleBookmark(
            postId: postId,
            predicate: "save",
            isActive: { self.savedPostIds.contains($0) },
            activate: { self.savedPostIds.insert($0) },
            deactivate: { self.savedPostIds.remove($0) }
        )
    }

    func toggleHide(postId: String) async {
        let wasHidden = hiddenPostIds.contains(postId)
        var removedPost: [(offset: Int, element: PostDelivery)] = []
        await toggleBookmark(
            postId: postId,
            predicate: "hide",
            isActive: { self.hiddenPostIds.contains($0) },
            activate: {
                self.hiddenPostIds.insert($0)
                if !wasHidden, self.items.first(where: { $0.id == postId })?.postType != .comment {
                    removedPost = self.removePost(id: $0)
                }
            },
            deactivate: { self.hiddenPostIds.remove($0) },
            onRollbackActivate: { self.restorePost(removedPost) }
        )
    }

    private func toggleBookmark(
        postId: String,
        predicate: String,
        isActive: @escaping (String) -> Bool,
        activate: @escaping (String) -> Void,
        deactivate: @escaping (String) -> Void,
        onRollbackActivate: @escaping () -> Void = {}
    ) async {
        let key = "\(postId)|\(predicate)"
        guard !inFlightBookmarkKeys.contains(key) else { return }
        inFlightBookmarkKeys.insert(key)
        defer { inFlightBookmarkKeys.remove(key) }

        let generation = listGeneration
        let wasActive = isActive(postId)
        if wasActive {
            deactivate(postId)
        } else {
            activate(postId)
        }
        do {
            let endpoint = wasActive
                ? Endpoint.unbookmark(entityType: "post", entityId: postId, predicate: predicate)
                : Endpoint.bookmark(entityType: "post", entityId: postId, predicate: predicate)
            let _: EmptyResponse = try await client.send(endpoint)
        } catch {
            guard generation == listGeneration else { return }
            if wasActive {
                activate(postId)
            } else {
                deactivate(postId)
                onRollbackActivate()
            }
        }
    }

    private func removePost(id: String) -> [(offset: Int, element: PostDelivery)] {
        let rows = pagination.items.enumerated().filter { $0.element.post.id == id }
        pagination.replaceItems(pagination.items.filter { $0.post.id != id })
        return rows
    }

    private func restorePost(_ snapshot: [(offset: Int, element: PostDelivery)]) {
        var rows = pagination.items
        guard let postId = snapshot.first?.element.post.id else { return }
        let current = rows.first { $0.post.id == postId }?.post
        let present = Set(rows.map(\.id))
        for (index, delivery) in snapshot where !present.contains(delivery.id) {
            var restored = delivery
            restored.post = current ?? delivery.post
            rows.insert(restored, at: min(index, rows.count))
        }
        pagination.replaceItems(rows)
    }
}
