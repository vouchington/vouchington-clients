import Foundation
import Observation
import VouchaAPI

@MainActor
@Observable
final class InlineNewsReader {
    private let client: APIClient
    private let viewer: String
    private let epoch: UInt64
    var onChange: ((String, Bool) -> Void)?
    private var pending: [String] = []
    private var generation = 0
    private var ignored = Set<String>()
    private var limit: Int?
    private var timer: Task<Void, Never>?
    private(set) var enabled = false
    private(set) var read = Set<String>()
    private(set) var saving = Set<String>()
    private(set) var failed = Set<String>()
    private(set) var refusals: [String: ArticleReadFeedback] = [:]

    init(client: APIClient, viewer: String) {
        self.client = client
        self.viewer = viewer
        epoch = client.sessionEpoch
    }

    func enable() async {
        generation += 1
        let request = generation
        guard !viewer.isEmpty,
              let response: NativeIdentityResponse = try? await client.send(.myIdentity, expectedSessionEpoch: epoch),
              request == generation, !Task.isCancelled, client.sessionEpoch == epoch, response.identity.id == viewer,
              response.identity.suspendedAt == nil else { return }
        enabled = true
    }

    func close() {
        generation += 1
        enabled = false
        ignored.removeAll()
        flush()
    }

    func resetPageReads() {
        // The new page omits unread flags. Preserve the baseline of an outstanding Mark unread.
        read.formIntersection(saving)
    }

    func receive(limit advertised: Int?, bookmarks: [String: [String: Bool]]?) {
        if let advertised, advertised > 0 { limit = min(limit ?? 25, advertised) }
        for (id, state) in bookmarks ?? [:] where !ignored.contains(id) && !saving.contains(id) {
            if state["read"] == true { read.insert(id) }
            if state["read"] == false { read.remove(id) }
        }
    }

    func passed(_ id: String) {
        guard enabled, epoch == client.sessionEpoch, limit != nil,
              !read.contains(id), !ignored.contains(id), saving.insert(id).inserted else { return }
        pending.append(id)
        refusals[id] = nil
        failed.remove(id)
        guard timer == nil else { return }
        timer = Task {
            do { try await Task.sleep(for: .milliseconds(200)) } catch { return }
            flush()
        }
    }

    @discardableResult
    func flush() -> Task<Void, Never>? {
        timer?.cancel()
        timer = nil
        guard !pending.isEmpty else { return nil }
        let ids = pending
        pending = []
        return Task { await submit(ids) }
    }

    private func submit(_ ids: [String]) async {
        var remaining = ids[...]
        defer { saving.subtract(remaining) }
        while let limit, !remaining.isEmpty, client.sessionEpoch == epoch {
            let chunk = Array(remaining.prefix(limit))
            do {
                switch try await client.markArticlesRead(chunk, viewer: viewer, epoch: epoch) {
                case let .smallerLimit(newLimit):
                    self.limit = min(self.limit ?? newLimit, newLimit)
                    continue
                case let .saved(confirmed):
                    guard client.sessionEpoch == epoch else { return }
                    let saved = Set(chunk).intersection(confirmed)
                    read.formUnion(saved)
                    for id in saved {
                        onChange?(id, true)
                    }
                    failed.formUnion(Set(chunk).subtracting(saved))
                }
            } catch {
                guard client.sessionEpoch == epoch else { return }
                failed.formUnion(chunk)
            }
            saving.subtract(chunk)
            remaining = remaining.dropFirst(chunk.count)
        }
    }

    func markUnread(_ id: String) async {
        guard enabled, epoch == client.sessionEpoch, read.contains(id), saving.insert(id).inserted else { return }
        defer { saving.remove(id) }
        let requestGeneration = generation
        failed.remove(id)
        refusals[id] = nil
        do {
            let _: EmptyResponse = try await client.send(
                .markRssFeedItemUnread(rssFeedItemId: id), expectedSessionEpoch: epoch
            )
            guard client.sessionEpoch == epoch else { return }
            if requestGeneration == generation { ignored.insert(id) }
            onChange?(id, false)
            read.remove(id)
            failed.remove(id)
        } catch {
            guard client.sessionEpoch == epoch else { return }
            failed.insert(id)
            refusals[id] = ArticleReadFeedback(error)
        }
    }
}
