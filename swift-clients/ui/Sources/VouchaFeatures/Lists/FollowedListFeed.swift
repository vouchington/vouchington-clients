import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaModels

struct FollowedFeedRow: Identifiable {
    enum Content {
        case article(RssFeedItem)
        case post(Post)
    }

    var id: String {
        entry.id
    }

    let articleElection: RssFeedItemElection?
    let articleVote: ElectionVoteChoice?
    let articleHtml: String?
    let entry: FollowedListEntry
    let content: Content
    var read: Bool

    let path: String

    private static func validId(_ id: String) -> Bool {
        !id.isEmpty && id.allSatisfy { $0.isLetter || $0.isNumber || $0 == "-" || $0 == "_" }
    }

    static func postPath(_ post: Post) -> String? {
        guard validId(post.id) else { return nil }
        if post.postType == .comment {
            guard let root = post.rootId, validId(root), root != post.id,
                  let kind = post.rootPostType?.routeSegment,
                  NativeRouteCatalogPatterns.postTypes.contains(kind) else { return nil }
            return "/\(kind)/\(root)/comment/\(post.id)"
        }
        let kind = post.postType.routeSegment
        guard NativeRouteCatalogPatterns.postTypes.contains(kind) else { return nil }
        return "/\(kind)/\(post.id)"
    }

    init?(_ id: String, page: FollowedListFeedResponse, baseURL: URL) {
        guard let entry = page.listItems[id], entry.id == id else { return nil }
        let key = entry.entityId
        guard Self.validId(key),
              page.bookmarks?[key]?["hide"] != true else { return nil }
        articleElection = page.rssFeedItemElections[key]
        articleVote = page.electionVotes[key]?.choice
        articleHtml = page.rssFeedItemContentHtml[key]
        self.entry = entry
        read = page.bookmarks?[key]?["read"] ?? entry.isRead
        switch entry.itemType {
        case .rssFeedItem:
            guard let item = page.rssFeedItems[key], item.id == key else { return nil }
            path = "/news?rss_item=\(key)"
            let url = VouchaURLResolver.absoluteString(for: page.rssFeedItemThumbnailUrl[key], relativeTo: baseURL)
            content = .article(item.applyingEmbed(page.rssFeedItemEmbeds[key]).replacingThumbnailURL(url))
        case .post:
            guard let post = page.posts[key], post.id == key,
                  let target = Self.postPath(post) else { return nil }
            path = target
            content = .post(post.hydrated(
                renderedHtml: nil,
                metrics: page.postsMetrics[key],
                election: page.postElections[key] ?? post.election,
                voteChoice: page.electionVotes[key]?.choice
            ))
        }
    }
}

@Observable
@MainActor
final class FollowedListFeed {
    let session: ListFollowSession
    var inline = false
    private var settings = ReaderPageSettings()
    private(set) var pages = CursorPaginationState<FollowedFeedRow>()
    private(set) var canEdit = false
    private(set) var pending = Set<String>()
    private(set) var failures = Set<String>()
    private var unread = Set<String>()

    init(session: ListFollowSession) {
        self.session = session
    }

    func reload() async {
        pages.reset()
        failures.removeAll()
        unread.removeAll()
        await loadMore()
    }

    func loadMore() async {
        guard var request = pages.beginNextPage() else { return }
        do {
            let enabled = try await session.verify()
            guard await prepare(request) else { return }
            canEdit = enabled
            repeat {
                let page: FollowedListFeedResponse = try await session.client.send(
                    .followedListFeed(after: request.cursor, limit: settings.pageSize(inline: inline)),
                    expectedSessionEpoch: session.epoch
                )
                guard pages.isCurrent(request) else { return }
                guard session.isCurrent else { throw VouchaError.sessionExpired }
                try Task.checkCancellation()
                let cursor = page.pageInfo.endCursor
                pages.complete(
                    request,
                    items: rows(page),
                    endCursor: cursor,
                    hasNextPage: page.pageInfo.hasNextPage && cursor?.isEmpty == false && cursor != request
                        .cursor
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

    private func prepare(_ request: CursorPageRequest) async -> Bool {
        guard pages.isCurrent(request) else { return false }
        guard request.cursor == nil else { return true }
        let latest = await session.client.readerPageSettings()
        guard pages.isCurrent(request), session.isCurrent, !Task.isCancelled else {
            pages.cancel(request)
            return false
        }
        settings = latest
        pages.applyReaderSettings(latest)
        return true
    }

    private func rows(_ page: FollowedListFeedResponse) -> [FollowedFeedRow] {
        var seen = Set(pages.items.map(\.id))
        return page.results.compactMap { ref -> FollowedFeedRow? in
            guard seen.insert(ref.id).inserted,
                  var row = FollowedFeedRow(ref.id, page: page, baseURL: session.client.baseURL)
            else { return nil }
            if unread.contains(row.entry.entityId) { row.read = false }
            return row
        }
    }

    func markUnread(_ row: FollowedFeedRow) async {
        let id = row.entry.entityId
        guard canEdit, session.isCurrent, pages.items.contains(where: { $0.id == row.id && $0.read }),
              pending.insert(id).inserted else { return }
        defer { pending.remove(id) }
        failures.remove(id)
        do {
            guard try await session.verify() else {
                canEdit = false
                return
            }
            let endpoint: Endpoint = row.entry.itemType == .post
                ? .markPostUnread(postId: id) : .markRssFeedItemUnread(rssFeedItemId: id)
            let _: EmptyResponse = try await session.client.send(
                endpoint.withHeaders(["X-Expected-Viewer-Id": session.viewerId]), expectedSessionEpoch: session.epoch
            )
            guard session.isCurrent else { return }
            unread.insert(id)
            pages.replaceItems(pages.items.map { original in
                var updated = original
                if updated.entry.entityId == id { updated.read = false }
                return updated
            })
        } catch {
            if session.isCurrent { failures.insert(id) }
        }
    }
}
