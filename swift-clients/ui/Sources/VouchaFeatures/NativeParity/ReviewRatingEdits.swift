import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

@MainActor
@Observable
final class ReviewRatingEdits {
    let client: APIClient
    let postId: String
    private let authorId: String
    let epoch: UInt64
    var original: [ReviewRating]
    var edits: [String: Int] = [:]
    private(set) var saveTask: Task<Void, Never>?
    var saving: Bool {
        saveTask != nil
    }

    private(set) var conflicts: Set<String> = []
    private(set) var inaccessible = false
    private(set) var needsRefresh = false
    var canSave: Bool {
        !inaccessible && !saving && !needsRefresh && conflicts.isEmpty && !edits.isEmpty && epoch == client.sessionEpoch
    }

    private(set) var retryAt: Date?
    var message: UiMessageKey? {
        didSet { retryAt = nil }
    }

    init(client: APIClient, postId: String, authorId: String, ratings: [ReviewRating]) {
        self.client = client
        self.postId = postId
        self.authorId = authorId
        epoch = client.sessionEpoch
        original = ratings
    }

    func select(_ score: Int, for rating: ReviewRating) {
        guard !inaccessible, !saving, !needsRefresh, epoch == client.sessionEpoch,
              (1 ... 5).contains(score), original.contains(rating) else { return }
        conflicts.remove(rating.topicId)
        message = nil
        edits[rating.topicId] = score == rating.rating ? nil : score
    }

    func save() {
        guard canSave else { return }
        saveTask = Task { await submit() }
    }

    func refresh() {
        guard needsRefresh, !saving, epoch == client.sessionEpoch else { return }
        saveTask = Task {
            defer { saveTask = nil }
            await reloadRatings()
        }
    }

    private func submit() async {
        defer { saveTask = nil }
        guard epoch == client.sessionEpoch else { return }
        do {
            let _: EmptyResponse = try await client.send(
                .replaceReviewRatings(postId: postId, original: original, edits: edits),
                expectedSessionEpoch: epoch
            )
            guard client.sessionEpoch == epoch else { return }
            for index in original.indices {
                if let score = edits[original[index].topicId] { original[index].rating = score }
            }
            edits.removeAll()
            message = .nativeSwiftCommonSaved
        } catch {
            guard client.sessionEpoch == epoch else { return }
            switch error {
            case let quota as ContributionAdmissionFailure
                where quota.code == "CONTRIBUTION_QUOTA_EXCEEDED" && quota.statusCode == 429:
                message = .sharedContributionRetryLater
                retryAt = quota.postingRetryDeadline()
            case let VouchaError.api(409, code), let VouchaError.apiMessage(409, code, _):
                message = .sharedRequestErrorPostWriteConflict
                if code != "POST_WRITE_SERIALIZATION_CONFLICT" {
                    needsRefresh = true
                    await reloadRatings()
                }
            default:
                message = .nativeCommonSomethingWentWrong
            }
        }
    }

    private func reloadRatings() async {
        do {
            let response: PostEnvelope = try await client.send(
                .post(idOrSlug: postId), expectedSessionEpoch: epoch
            )
            let post = response.post
            guard epoch == client.sessionEpoch,
                  post.id == postId, post.createdById == authorId, post.postType == .review,
                  post.canEditContent == true, let latest = post.reviewTopicRatings else { return }

            reconcile(latest)
        } catch {
            guard epoch == client.sessionEpoch else { return }
            if let failure = error as? VouchaError {
                if case .notFound = failure { inaccessible = true }
                if [403, 410].contains(failure.apiStatusCode ?? 0) { inaccessible = true }
            }
            needsRefresh = !inaccessible
            message = inaccessible ? nil : .nativeCommonSomethingWentWrong
        }
    }

    func updateFromThread(_ latest: [ReviewRating]) {
        guard epoch == client.sessionEpoch, !saving else { return }
        reconcile(latest)
    }

    private func reconcile(_ latest: [ReviewRating]) {
        guard !latest.isEmpty, Set(latest.map(\.topicId)).count == latest.count else { return }
        // A thread read may simply catch up to our last successful PUT. Only a new baseline
        // can resolve a stale-write refusal, and edits belong to topic IDs regardless of order.
        let previous = Dictionary(original.map { ($0.topicId, $0) }, uniquingKeysWith: { first, _ in first })
        let changed = latest.count != original.count || latest.contains {
            previous[$0.topicId]?.rating != $0.rating || previous[$0.topicId]?.orderIndex != $0.orderIndex
        }
        var newer = false
        for row in latest {
            guard let prior = previous[row.topicId]?.updatedAt else { continue }
            guard let updated = row.updatedAt, updated >= prior else { return }
            if updated > prior { newer = true }
        }
        original = latest
        guard changed || (needsRefresh && newer) else { return }
        var draft: [String: Int] = [:]
        for rating in latest {
            let id = rating.topicId
            guard let score = edits[id], score != rating.rating else { continue }
            draft[id] = score
            if previous[id]?.rating != rating.rating { conflicts.insert(id) }
        }
        edits = draft
        conflicts.formIntersection(draft.keys)
        message = needsRefresh && conflicts.isEmpty && !draft.isEmpty ? .sharedRequestErrorPostWriteConflict : nil
        needsRefresh = false
    }
}
