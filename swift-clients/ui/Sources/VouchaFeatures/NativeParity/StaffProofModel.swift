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
    let facts: StaffProofFacts

    @MainActor
    init?(thread: NativeCommentThreadViewModel, admin: Bool, viewer: PostReadViewer?) {
        guard admin, let viewer, viewer.id == thread.currentUserId, viewer.epoch == thread.threadEpoch,
              thread.isSignedIn, thread.sessionIsActive, thread.client?.sessionEpoch == viewer.epoch,
              let post = thread.rootPost, post.deletedAt == nil, post.placeholderState == nil,
              UUID(uuidString: post.id) != nil,
              post.postType != .comment, post.postType != .topicRecommendation,
              thread.communityReviewState?.isReadOnly != true,
              let facts = try? StaffProofFacts(post) else { return nil }
        postId = post.id
        self.viewer = viewer.id
        epoch = viewer.epoch
        own = post.createdById == viewer.id
        self.facts = facts
    }
}

@MainActor
@Observable
final class StaffProofModel {
    private let thread: NativeCommentThreadViewModel
    private let target: StaffProofTarget
    private var active = true
    private var saved: String?
    private var topicNames: [String: String] = [:]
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

    var ratings: [ReviewRating] {
        current ? thread.rootPost?.reviewTopicRatings ?? [] : []
    }

    var experience: [StaffProofExperience]? {
        guard current, let post = thread.rootPost else { return nil }
        return StaffProofExperience.rows(post, topicNames: topicNames)
    }

    var mayVerify: Bool {
        token != nil && experience != nil && !target.own && status?.canVerify == true && status?.proofVerified == false
    }

    var needsRefresh: Bool {
        mayVerify && status.map(target.facts.matches) == false
    }

    var canVerify: Bool {
        !busy && mayVerify && !needsRefresh && saved == token
    }

    private(set) var preview: StaffProofPreview?

    func openPreview() async {
        await download { preview = try StaffProofPreview(data: $0) }
    }

    func selectPage(_ page: Int) {
        guard current, preview?.show(page) != true else { return }
        clearReview()
        failure = .sharedProofLoadFailed
    }

    private func clearReview() {
        saved = nil
        preview = nil
    }

    func close() {
        active = false
        status = nil
        clearReview()
    }

    private func read(_ client: APIClient) async throws {
        status = nil
        let response: StaffProofStatus = try await client.send(
            .authorProof(postId: target.postId), expectedSessionEpoch: target.epoch
        )
        guard current else { return }
        status = response
    }

    /// Referral summaries carry slugs for a subset of claims. Bind names to the displayed post instead.
    private func loadTopics(_ client: APIClient) async throws {
        topicNames = [:]
        guard token != nil, case let .array(ids) = thread.rootPost?.structuredData?.receivedFields["topic_ids"],
              ids.count <= 5 else { return }
        var names: [String: String] = [:]
        for item in ids {
            guard current, case let .string(id) = item, UUID(uuidString: id) != nil, names[id] == nil else { return }
            let result: TopicDetailResponse = try await client.send(.topic(id: id), expectedSessionEpoch: target.epoch)
            guard current else { return }
            guard result.topic.id == id,
                  !result.topic.name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
            else { throw URLError(.badServerResponse) }
            names[id] = result.topic.name
        }
        topicNames = names
    }

    func load() async {
        active = true
        await perform(.sharedProofLoadFailed) { client in
            try await self.read(client)
            try await self.loadTopics(client)
        }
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
            guard token == self.token else {
                self.clearReview()
                return
            }
            if !self.needsRefresh { self.saved = token }
        }
    }

    func refresh() async {
        await perform(.sharedProofLoadFailed) { client in
            await self.thread.reloadCurrentThread()
            guard self.current else { return }
            try await self.read(client)
            try await self.loadTopics(client)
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
            guard self.current else { return }
            do {
                try await self.read(client)
            } catch {
                if self.current { self.failure = .sharedProofLoadFailed }
            }
        }
    }

    private func perform(_ errorKey: UiMessageKey, action: (APIClient) async throws -> Void) async {
        guard current, !busy, let client = thread.client else { return }
        busy = true
        clearReview()
        failure = nil
        defer { busy = false }
        do {
            try await action(client)
        } catch {
            if current {
                status = nil
                clearReview()
                failure = errorKey
            }
        }
    }
}
