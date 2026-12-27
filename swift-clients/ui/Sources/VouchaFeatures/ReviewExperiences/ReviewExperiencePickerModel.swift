import Observation
import VouchaAPI
import VouchaModels

/// The experiences a review links to, chosen from the member's own.
@Observable
@MainActor
final class ReviewExperiencePickerModel {
    private let client: APIClient?
    let edit: ReviewExperienceEdit?
    private let epoch: UInt64?
    let userId: String?
    var linkLimit: Int?
    private(set) var selected: [ReviewLinkedExperience] = []
    private var candidates: [ReviewLinkedExperience] = []
    private var cursor: String?
    private(set) var hasLoaded = false
    private(set) var hasMore = true
    private(set) var isLoading = false
    private(set) var loadFailed = false
    private var generation = 0

    init(client: APIClient?, userId: String?, edit: ReviewExperienceEdit? = nil) {
        self.edit = edit
        epoch = client?.sessionEpoch
        selected = edit?.saved ?? []
        self.client = client
        self.userId = userId
    }

    var isAvailable: Bool {
        client != nil && userId != nil && client?.sessionEpoch == epoch
    }

    /// Chosen experiences first, so a choice stays listed while more pages arrive.
    var choices: [ReviewLinkedExperience] {
        var seen = Set<String>()
        return ((edit?.saved ?? []) + selected + candidates).filter { seen.insert($0.id).inserted }
    }

    var submittedIds: [String]? {
        let ids = selected.map(\.id)
        if let edit { return Set(ids) == Set(edit.saved.map(\.id)) ? nil : ids }
        return ids.isEmpty ? nil : ids
    }

    func isSelected(_ id: String) -> Bool {
        selected.contains { $0.id == id }
    }

    func canChange(_ id: String) -> Bool {
        isSelected(id) || linkLimit.map { selected.count + (edit?.preservedCount ?? 0) < $0 } ?? true
    }

    func setSelected(_ experience: ReviewLinkedExperience, _ isOn: Bool) {
        guard isOn else {
            selected.removeAll { $0.id == experience.id }
            return
        }
        guard !isSelected(experience.id), canChange(experience.id) else { return }
        selected.append(experience)
    }

    func loadMore() async {
        guard let client, let userId, let epoch, isAvailable, !isLoading, hasMore else { return }
        isLoading = true
        loadFailed = false
        let requested = generation
        defer { if requested == generation { isLoading = false } }
        do {
            if linkLimit == nil {
                let limits: ContentLimitsResponse = try await client.send(
                    .contentLimits(), expectedSessionEpoch: epoch
                )
                guard requested == generation, isAvailable else { return }
                linkLimit = limits.reviewExperienceLinksMaxItems
            }
            let page: AuthorExperiencesPage = try await client.send(
                .authorExperiences(creatorId: userId, after: cursor), expectedSessionEpoch: epoch
            )
            guard requested == generation, isAvailable else { return }
            candidates += page.results.compactMap { result in
                guard let post = page.posts[result.entityId],
                      post.isAnonymous == (edit?.isAnonymous ?? false) else { return nil }
                return ReviewLinkedExperience(
                    id: post.id,
                    title: post.title ?? "",
                    linguaRsDetectedLanguage: post.linguaRsDetectedLanguage
                )
            }
            cursor = page.pageInfo.endCursor
            hasMore = page.pageInfo.hasNextPage
            hasLoaded = true
        } catch {
            guard requested == generation, isAvailable else { return }
            loadFailed = !(error is CancellationError)
        }
    }

    func reset() {
        generation += 1
        selected = []
        candidates = []
        cursor = nil
        hasLoaded = false
        hasMore = true
        isLoading = false
        loadFailed = false
    }
}
