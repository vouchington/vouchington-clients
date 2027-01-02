import Observation
import VouchaAPI
import VouchaCore
import VouchaModels

private struct FollowedListsResponse: Decodable {
    let results: [ListReference]
    let pageInfo: Page<ListReference>.PageInfo
    let lists: [String: UserList]
    let unavailableListIds: [String]
}

struct FollowedList: Identifiable {
    let id: String
    let list: UserList?
    let number: Int
}

@Observable
@MainActor
final class FollowedLists {
    let session: ListFollowSession
    private(set) var pages = CursorPaginationState<FollowedList>()
    private(set) var canUnfollow = false
    private(set) var removing = Set<String>()
    private(set) var removalFailures = Set<String>()
    private(set) var feedVersion = 0
    private var number = 0
    private var removed = Set<String>()

    init(session: ListFollowSession) {
        self.session = session
    }

    func reload() async {
        guard removing.isEmpty else { return }
        feedVersion += 1
        pages.reset()
        removed.removeAll()
        number = 0
        removalFailures.removeAll()
        await loadMore()
    }

    func loadMore() async {
        guard var request = pages.beginNextPage() else { return }
        do {
            let enabled = try await session.verify()
            guard pages.isCurrent(request) else { return }
            canUnfollow = enabled
            repeat {
                let response: FollowedListsResponse = try await session.client.send(
                    .followedLists(after: request.cursor), expectedSessionEpoch: session.epoch
                )
                guard pages.isCurrent(request) else { return }
                guard session.isCurrent else { throw VouchaError.sessionExpired }
                try Task.checkCancellation()
                let cursor = response.pageInfo.endCursor
                pages.complete(
                    request, items: rows(response),
                    endCursor: cursor,
                    hasNextPage: response.pageInfo.hasNextPage && cursor?.isEmpty == false && cursor != request.cursor
                )
                guard let next = pages.continueThroughEmptyPage() else { return }
                request = next
            } while true
        } catch {
            if !session.isCurrent {
                pages.reset()
            } else if Task.isCancelled {
                pages.cancel(request)
            } else {
                pages.fail(request, error: error as? VouchaError ?? .api(statusCode: 0, preconditionCode: nil))
            }
        }
    }

    func unfollow(_ id: String) async {
        guard canUnfollow, session.isCurrent,
              pages.items.contains(where: { $0.id == id }), removing.insert(id).inserted else { return }
        removalFailures.remove(id)
        defer { removing.remove(id) }
        do {
            try await session.setFollowing(false, id: id)
            feedVersion += 1
            removed.insert(id)
            pages.remove { $0.id == id }
        } catch {
            if session.isCurrent { removalFailures.insert(id) }
        }
    }

    func applyDetailChange(_ list: UserList, following: Bool) {
        guard session.isCurrent else { return }
        removalFailures.remove(list.id)
        feedVersion += 1
        if following {
            removed.remove(list.id)
            guard !pages.items.contains(where: { $0.id == list.id }) else { return }
            number += 1
            pages.replaceItems([FollowedList(id: list.id, list: list, number: number)] + pages.items)
        } else {
            removed.insert(list.id)
            pages.remove { $0.id == list.id }
        }
    }

    private func rows(_ response: FollowedListsResponse) -> [FollowedList] {
        var seen = removed.union(pages.items.map(\.id))
        var result: [FollowedList] = []
        for id in response.unavailableListIds where seen.insert(id).inserted {
            number += 1
            result.append(FollowedList(id: id, list: nil, number: number))
        }
        for reference in response.results {
            let id = reference.id
            guard seen.insert(id).inserted,
                  let list = response.lists[id], list.id == id, list.visibility == .public,
                  list.removedAt == nil else { continue }
            result.append(FollowedList(id: id, list: list, number: 0))
        }
        return result
    }
}
