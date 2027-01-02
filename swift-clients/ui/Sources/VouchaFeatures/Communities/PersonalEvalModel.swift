import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

@MainActor
@Observable
final class PersonalEvalModel {
    private let client: APIClient
    private let epoch: UInt64
    private let slug: String?
    private var observation: SessionInvalidationObservation?
    private(set) var ended = false
    private(set) var busy = false
    private(set) var options: PersonalEvalOptions?
    private(set) var suites: [PersonalEvalSuite] = []
    private(set) var keys: [PersonalEvalKey] = []
    private(set) var cases: [PersonalEvalCase] = []
    private(set) var selected: String?
    private(set) var notice: UiMessageKey?
    private(set) var error: UiMessageKey?
    private(set) var queued: String?
    private var seen: Set<String> = []
    private var caseCursors: Set<String> = []
    private(set) var caseCursor: String?
    var rule = ""
    var sample = ""
    var matches = false
    var action = CommunityAutomodActionSetting.recordOnly

    init(client: APIClient, slug: String?) {
        self.client = client
        self.slug = slug
        epoch = client.sessionEpoch
        observation = client.observeSessionEpochChanges { [weak self] in self?.end() }
        if client.sessionEpoch != epoch { end() }
    }

    var next: String? {
        guard let cursor = options?.nextCursor, !cursor.isEmpty, !seen.contains(cursor) else { return nil }
        return cursor
    }

    private var current: Bool {
        !ended && epoch == client.sessionEpoch
    }

    private func clear() {
        keys = []
        suites = []
        options = nil
        seen.removeAll()
        selected = nil
        cases = []
        caseCursors.removeAll()
        caseCursor = nil
    }

    func end() {
        ended = true
        clear()
        (rule, sample) = ("", "")
        queued = nil
        notice = nil
        error = nil
    }

    func refresh(older: Bool = false) async {
        guard current, !busy, !older || next != nil else { return }
        busy = true
        defer { busy = false }
        await load(before: older ? next : nil)
    }

    private func load(before: String? = nil) async {
        error = nil
        do {
            if let slug {
                let result: PersonalEvalOptions = try await client.send(
                    .personalEvals(slug, before: before), expectedSessionEpoch: epoch
                )
                guard current else { return }
                if let before { seen.insert(before) } else { clear() }
                options = result
                keys = result.keys
                var ids = Set(suites.map(\.id))
                suites += result.sets.filter { ids.insert($0.id).inserted }
            } else {
                let result: PersonalEvalKeys = try await client.send(.myEvalKeys(), expectedSessionEpoch: epoch)
                if current { keys = result.results }
            }
        } catch {
            guard current else { return }
            clear()
            self.error = slug == nil ? .extractedCommunitiesPersonalEvalsRetryKeys
                : .extractedCommunitiesPersonalEvalsRefreshFailed
        }
    }

    func loadCases(_ id: String, older: Bool = false) async {
        guard current, !busy, suites.contains(where: { $0.id == id }),
              !older || (selected == id && caseCursor != nil) else { return }
        busy = true
        defer { busy = false }
        let before = older ? caseCursor : nil
        do {
            let page: Page<PersonalEvalCase> = try await client.send(
                .personalEvalCases(id, before: before), expectedSessionEpoch: epoch
            )
            guard current else { return }
            if let before { caseCursors.insert(before) } else {
                selected = id
                cases = []
                caseCursors.removeAll()
            }
            var ids = Set(cases.map(\.id))
            cases += page.results.filter { ids.insert($0.id).inserted }
            let cursor = page.pageInfo.endCursor
            caseCursor = page.pageInfo.hasNextPage ? cursor.flatMap {
                $0.isEmpty || caseCursors.contains($0) ? nil : $0
            } : nil
        } catch {
            guard current else { return }
            clear()
            self.error = .extractedCommunitiesPersonalEvalsRefreshFailed
        }
    }

}

extension PersonalEvalModel {
    func save(provider: String, key: String) async {
        guard let slug, options != nil, (12 ... 512).contains(key.utf16.count) else { return }
        await mutate(.extractedCommunitiesPersonalEvalsSaved) {
            let _: PersonalEvalSavedKey = try await client.send(
                .saveEvalKey(slug, provider: provider, key: key), expectedSessionEpoch: epoch
            )
        }
    }

    func remove(_ key: PersonalEvalKey) async {
        guard keys.contains(where: { $0.id == key.id }) else { return }
        await mutate(.extractedCommunitiesPersonalEvalsRemoved) {
            let response: PersonalEvalRemovedKey = try await client.send(
                .removeEvalKey(key.id), expectedSessionEpoch: epoch
            )
            guard response.removed else { throw CancellationError() }
        }
    }

    func create() async {
        guard let slug, options != nil, canCreate, action.isSelectable else { return }
        await mutate(.extractedCommunitiesPersonalEvalsCreated) {
            let _: PersonalEvalAdmission = try await client.send(
                .createEvalSuite(slug, rule: rule, text: sample, matches: matches, action: action.rawValue),
                expectedSessionEpoch: epoch
            )
            (rule, sample, matches) = ("", "", false)
        }
    }

    func run(_ suite: PersonalEvalSuite, with key: PersonalEvalKey) async {
        guard let slug, keys.contains(where: { $0.id == key.id && $0.provider == key.provider }),
              suites.contains(where: { $0.id == suite.id && key.supports($0) }) else { return }
        await mutate(.extractedCommunitiesPersonalEvalsQueued) {
            let response: PersonalEvalAdmission = try await client.send(
                .runPersonalEval(slug, set: suite.id, key: key.id), expectedSessionEpoch: epoch
            )
            if current { queued = response.id }
        }
    }

    private func mutate(_ success: UiMessageKey, perform: () async throws -> Void) async {
        guard current, !busy else { return }
        busy = true
        defer { busy = false }
        notice = nil
        error = nil
        queued = nil
        do {
            try await perform()
            guard current else { return }
            notice = success
            clear()
            await load()
        } catch {
            guard current else { return }
            if let refusal = Self.refusal(error, saving: success == .extractedCommunitiesPersonalEvalsSaved) {
                self.error = refusal
            } else {
                clear()
                self.error = .extractedCommunitiesPersonalEvalsFailed
            }
        }
    }
}
