import Foundation
import Observation
import VouchaAPI
import VouchaLocalization
import VouchaModels

struct StaffProofTarget: Hashable {
    let postId: String
    let viewer: String
    let epoch: UInt64
    let own: Bool
    let facts: Data

    @MainActor
    init?(thread: NativeCommentThreadViewModel, admin: Bool, viewer: PostReadViewer?) {
        guard admin, let viewer, viewer.id == thread.currentUserId, viewer.epoch == thread.threadEpoch,
              thread.isSignedIn, thread.sessionIsActive, thread.client?.sessionEpoch == viewer.epoch,
              let post = thread.rootPost, post.deletedAt == nil, post.placeholderState == nil,
              UUID(uuidString: post.id) != nil,
              post.postType != .comment, post.postType != .topicRecommendation,
              thread.communityReviewState?.isReadOnly != true,
              let facts = try? Self.renderedFacts(post) else { return nil }
        postId = post.id
        self.viewer = viewer.id
        epoch = viewer.epoch
        own = post.createdById == viewer.id
        self.facts = facts
    }

    private static func renderedFacts(_ post: Post) throws -> Data {
        let encoder = JSONEncoder()
        encoder.keyEncodingStrategy = .convertToSnakeCase
        let data = try encoder.encode(post.structuredData)
        let ratings: [[String: Any]] = (post.reviewTopicRatings ?? []).sorted { $0.topicId < $1.topicId }
            .map { ["topic_id": $0.topicId, "rating": $0.rating] }
        var elements: [Any] = [try JSONSerialization.jsonObject(with: data, options: .fragmentsAllowed), ratings]
        if let key = post.experienceTemplateKey, !key.isEmpty { elements.append(key) }
        return try JSONSerialization.data(withJSONObject: elements, options: .sortedKeys)
    }

    func matches(_ status: StaffProofStatus) -> Bool {
        guard let raw = status.proofFacts, let array = try? JSONSerialization.jsonObject(with: Data(raw.utf8)) as? [Any]
        else { return false }
        return (try? JSONSerialization.data(withJSONObject: array, options: .sortedKeys)) == facts
    }
}

@MainActor
@Observable
final class StaffProofModel {
    private let thread: NativeCommentThreadViewModel
    private let target: StaffProofTarget
    private var active = true
    private var saved: String?
    private(set) var status: StaffProofStatus?
    private(set) var busy = false
    private(set) var failure: UiMessageKey?

    init(thread: NativeCommentThreadViewModel, target: StaffProofTarget) {
        self.thread = thread
        self.target = target
    }

    private var current: Bool {
        active && !Task.isCancelled && target == StaffProofTarget(
            thread: thread, admin: true, viewer: PostReadViewer(id: target.viewer, epoch: target.epoch)
        )
    }

    var token: String? {
        guard current, let status, status.hasProof, let token = status.proofId, UUID(uuidString: token) != nil else {
            return nil
        }
        return token
    }

    var mayVerify: Bool {
        token != nil && !target.own && status?.canVerify == true && status?.proofVerified == false
    }

    var needsRefresh: Bool {
        mayVerify && status.map(target.matches) == false
    }

    var canVerify: Bool {
        !busy && mayVerify && !needsRefresh && saved == token
    }

    func close() {
        active = false
        status = nil
        saved = nil
    }

    private func read(_ client: APIClient) async throws {
        status = nil
        let response: StaffProofStatus = try await client.send(
            .authorProof(postId: target.postId), expectedSessionEpoch: target.epoch
        )
        guard current else { return }
        status = response
    }

    func load() async {
        active = true
        await perform(.sharedProofLoadFailed) { client in try await self.read(client) }
    }

    func download(save: (Data) throws -> Void) async {
        guard let token else { return }
        await perform(.sharedProofLoadFailed) { client in
            let bytes = try await client.downloadProof(
                postId: self.target.postId, proofId: token, expectedEpoch: self.target.epoch
            )
            guard self.current else { return }
            try save(bytes)
            try await self.read(client)
            if token == self.token, !self.needsRefresh { self.saved = token }
        }
    }

    func refresh() async {
        await perform(.sharedProofLoadFailed) { client in
            await self.thread.reloadCurrentThread()
            if self.current { try await self.read(client) }
        }
    }

    func verify() async {
        guard canVerify, let token else { return }
        await perform(.sharedProofUpdateFailed) { client in
            try await self.read(client)
            guard self.token == token, self.mayVerify, !self.needsRefresh else { return }
            try await client.verifyProof(postId: self.target.postId, proofId: token, expectedEpoch: self.target.epoch)
            guard self.current else { return }
            self.status = nil
            await self.thread.reloadCurrentThread()
            if self.current { try await self.read(client) }
        }
    }

    private func perform(_ errorKey: UiMessageKey, action: (APIClient) async throws -> Void) async {
        guard current, !busy, let client = thread.client else { return }
        busy = true
        saved = nil
        failure = nil
        defer { busy = false }
        do {
            try await action(client)
        } catch {
            if current {
                status = nil
                failure = errorKey
            }
        }
    }
}
