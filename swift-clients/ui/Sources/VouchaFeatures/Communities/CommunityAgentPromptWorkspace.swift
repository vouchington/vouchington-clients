import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

@MainActor
@Observable
final class CommunityAgentPromptWorkspace {
    private(set) var selectedPromptId: String?
    func selectPrompt(_ id: String) {
        guard pagination.items.contains(where: { $0.id == id }) else { return }
        if selectedPromptId != id { dropEdits() }
        selectedPromptId = id
    }

    var draftPrompt = ""
    var draftModelName = ""
    var draftModelProvider = ""
    var draftAction = CommunityAutomodActionSetting.recordOnly
    /// The action chosen for the selected rule; `nil` until the person picks one, so it is never echoed back.
    var editedAction: CommunityAutomodActionSetting?
    /// What the person typed over the selected rule's text; `nil` until they type.
    var editedPrompt: String? {
        didSet { if !isBlankEdit { showsPromptRequired = false } }
    }

    /// An update was refused because the box was cleared, and it is still blank.
    var showsPromptRequired = false
    /// Text saves still running, counted per rule. Only a save's own end lowers its count.
    var runningTextSaves: [String: Int] = [:]
    var pagination = CursorPaginationState<CommunityAgentPrompt>()
    private(set) var slotInfo: CommunityAgentPromptSlotInfo?
    private(set) var isCreating = false
    private(set) var isRefreshing = false
    private(set) var refreshError: VouchaError?
    private(set) var creationLimitReached = false
    private(set) var notice: UiVerbatimText?
    private let client: APIClient?
    private let slug: String
    private(set) var revision = 0
    private(set) var closings = 0
    /// `closings` when the shown rows were read, and whether the screen has closed since it was last read.
    private(set) var rowsClosings = 0
    private(set) var isClosed = false

    init(client: APIClient?, slug: String) {
        self.client = client
        self.slug = slug
    }

    func invalidate() {
        revision += 1
        pagination.invalidateRequestsPreservingPage()
        isRefreshing = false
    }

    func reload() async {
        guard let client else { return }
        isClosed = false
        invalidate()
        let revision = revision
        isRefreshing = true
        refreshError = nil
        creationLimitReached = false
        notice = nil
        defer { if revision == self.revision { isRefreshing = false } }
        do {
            let response: CommunityAgentPromptsResponse = try await client.send(
                .communityAgentPrompts(idOrSlug: slug, limit: 25)
            )
            guard revision == self.revision, !Task.isCancelled else { return }
            let shown = selectedPrompt
            pagination.reset(items: response.communityAgentPrompts)
            pagination.restoreContinuation(
                endCursor: response.pageInfo.endCursor,
                hasMore: response.pageInfo.hasNextPage
            )
            slotInfo = response.slotInfo
            rowsClosings = closings
            if selectedPrompt == nil { selectedPromptId = nil }
            reconcileEdits(after: shown)
        } catch {
            guard revision == self.revision, !Task.isCancelled, !(error is CancellationError) else { return }
            refreshError = error as? VouchaError ?? .unexpected(error.localizedDescription)
        }
    }

    func loadMore() async {
        guard !isCreating, !isRefreshing else { return }
        if refreshError != nil {
            await reload()
        } else {
            await fetchPage()
        }
    }

    private func fetchPage() async {
        guard let client, let request = pagination.beginNextPage() else { return }
        let revision = revision
        do {
            let response: CommunityAgentPromptsResponse = try await client.send(
                .communityAgentPrompts(idOrSlug: slug, after: request.cursor, limit: 25)
            )
            guard revision == self.revision else { return }
            guard !Task.isCancelled else {
                pagination.cancel(request)
                return
            }
            guard pagination.complete(
                request, items: response.communityAgentPrompts,
                endCursor: response.pageInfo.endCursor, hasNextPage: response.pageInfo.hasNextPage
            ) else { return }
            slotInfo = response.slotInfo
        } catch {
            guard revision == self.revision else { return }
            if error is CancellationError || Task.isCancelled {
                pagination.cancel(request)
            } else {
                pagination.fail(request, error: error as? VouchaError ?? .unexpected(error.localizedDescription))
            }
        }
    }

    @discardableResult
    func create(prompt: String, modelName: String? = nil, modelProvider: String? = nil) async -> Bool {
        let submittedPrompt = prompt
        let prompt = prompt.trimmingCharacters(in: .whitespacesAndNewlines)
        let action = draftAction
        guard !isCreating, !isLoading, !prompt.isEmpty, let client else { return false }
        revision += 1
        let revision = revision
        isCreating = true
        creationLimitReached = false
        notice = nil
        defer { isCreating = false }
        do {
            let _: EmptyResponse = try await client.send(.createCommunityAgentPrompt(
                idOrSlug: slug, prompt: prompt,
                modelName: modelName?.trimmedOrNil, modelProvider: modelProvider?.trimmedOrNil,
                automodAction: action
            ))
            if draftPrompt == submittedPrompt {
                draftPrompt = ""
            }
            if draftAction == action {
                draftAction = .recordOnly
            }
            guard revision == self.revision, !Task.isCancelled else { return false }
            await reload()
            return revision + 1 == self.revision
        } catch {
            guard revision == self.revision, !Task.isCancelled else { return false }
            switch error as? VouchaError {
            case let .apiMessage(409, "COMMUNITY_AGENT_PROMPT_LIMIT_REACHED", message):
                creationLimitReached = true
                notice = message.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
                    ? .message(.nativeSwiftCommunityStatusActionFailed) : .verbatim(message)
            case .api(409, "COMMUNITY_AGENT_PROMPT_LIMIT_REACHED"):
                creationLimitReached = true
                notice = .message(.nativeSwiftCommunityStatusActionFailed)
            default:
                notice = .message(.nativeSwiftCommunityStatusActionFailed)
            }
            return false
        }
    }
}

extension CommunityAgentPromptWorkspace {
    var selectedPrompt: CommunityAgentPrompt? {
        pagination.items.first { $0.id == selectedPromptId }
    }

    var isLoading: Bool {
        isRefreshing || pagination.isLoading
    }

    func acknowledgeDeletion(_ id: String, ifCurrent revision: Int) {
        guard revision == self.revision else { return }
        pagination.remove { $0.id == id }
        if selectedPromptId == id {
            selectedPromptId = nil
            dropEdits()
        }
    }

    func reload(ifCurrent revision: Int) async {
        guard revision == self.revision else { return }
        await reload()
    }

    /// The rules screen closed, so a write that finishes later does not start a list read.
    func close() {
        closings += 1
        isClosed = true
        invalidate()
    }
}
