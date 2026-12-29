import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

@Observable
@MainActor
public final class DirectMessagesViewModel {
    var conversationPagination = CursorPaginationState<DirectConversation>()
    public internal(set) var conversations: [DirectConversation] {
        get { conversationPagination.items }
        set { conversationPagination.replaceItems(newValue) }
    }

    public internal(set) var messages: [DirectMessage] = []
    public internal(set) var participants: [ConversationParticipant] = []
    public internal(set) var userResults: [PublicUser] = []
    public internal(set) var participantUserResults: [PublicUser] = []
    public internal(set) var state: LoadState = .idle
    public internal(set) var threadState: LoadState = .idle
    public internal(set) var hasMoreConversations: Bool {
        get { conversationPagination.hasMore }
        set {
            conversationPagination.restoreContinuation(
                endCursor: conversationPagination.endCursor,
                hasMore: newValue
            )
        }
    }

    public internal(set) var hasMoreMessages = true
    public internal(set) var selectedConversationId: String? {
        didSet {
            if oldValue != selectedConversationId {
                selectionGeneration += 1
                needsThreadRefresh = false
                participantNotice = nil
            }
        }
    }

    public internal(set) var participantAddPolicy: ConversationParticipantAddPolicy = .ownerOnly

    public var isOwner: Bool {
        guard let currentUserId else { return false }
        return participants.contains { $0.userId == currentUserId && $0.role == "owner" }
    }

    public var canAddParticipants: Bool {
        isOwner || participantAddPolicy == .allMembers
    }

    let replyAttempts = ReplyAttempts()
    let client: APIClient
    private let accountEpoch: UInt64
    public let currentUserId: String?
    var messageCursor: String?
    private var pendingInboxReload = false
    var threadLoadGeneration = 0
    private(set) var selectionGeneration = 0
    enum RosterChange {
        case active([String])
        case left
    }

    var changedRostersDuringInboxLoad: [String: RosterChange] = [:]
    var messagePageRevision = 0
    var needsThreadRefresh = false
    var participantNotice: UiMessageKey?
    var participantLoadFailed = false
    var participantRevisions: [String: Int] = [:]
    var participantMutations: [String: Task<Void, Never>] = [:]
    var loadingMoreMessageRequestKeys = Set<String>()
    var isCreatingConversation = false
    var nextUserSearchRequestID = 0
    var nextParticipantSearchRequestID = 0

    public init(client: APIClient, currentUserId: String? = nil) {
        self.client = client
        accountEpoch = client.sessionEpoch
        self.currentUserId = currentUserId
    }

    var isLoadingConversations: Bool {
        conversationPagination.isLoading
    }

    var conversationLoadError: VouchaError? {
        conversationPagination.lastError
    }

    public func loadInbox() async {
        guard conversations.isEmpty else { return }
        await reloadInbox()
    }

    public func reloadInbox() async {
        guard !conversationPagination.isLoading else {
            pendingInboxReload = true
            return
        }
        await reloadInboxReplacingExistingConversations()
    }

    public func loadMoreConversations() async {
        await loadNextConversationPage()
    }

    private func reloadInboxReplacingExistingConversations() async {
        pendingInboxReload = false
        var existingPagination = conversationPagination
        // Keep the live rows available for roster changes until the replacement page arrives.
        conversationPagination.reset(items: existingPagination.items)
        await loadNextConversationPage(replacing: true)
        if case .error = state {
            existingPagination.replaceItems(conversations)
            conversationPagination = existingPagination
        }
    }

    private func loadNextConversationPage(replacing: Bool = false) async {
        guard isCurrentAccount, let request = conversationPagination.beginNextPage() else { return }
        defer {
            changedRostersDuringInboxLoad.removeAll()
            if pendingInboxReload {
                pendingInboxReload = false
                Task { await reloadInboxReplacingExistingConversations() }
            }
        }
        state = .loading
        do {
            let page: Page<DirectConversation> = try await sendForAccount(.myMessages(after: request.cursor))
            guard isCurrentAccount, !pendingInboxReload else {
                conversationPagination.cancel(request)
                return
            }
            guard conversationPagination.isCurrent(request) else { return }
            retainNewerRows(than: page.results, replacing: replacing)
            conversationPagination.complete(
                request,
                items: page.results.compactMap { row in
                    switch changedRostersDuringInboxLoad[row.id] {
                    case .left: nil
                    case let .active(names): row.withParticipantUsernames(names)
                    case nil: row
                    }
                },
                endCursor: page.pageInfo.endCursor,
                hasNextPage: page.pageInfo.hasNextPage
            )
            state = .loaded
        } catch {
            guard isCurrentAccount, !pendingInboxReload else { return }
            let error = vouchaError(from: error)
            conversationPagination.fail(request, error: error)
            state = .error(error)
        }
    }

    private func retainNewerRows(than rows: [DirectConversation], replacing: Bool) {
        guard !changedRostersDuringInboxLoad.isEmpty else {
            if replacing { conversations = [] }
            return
        }
        // Append keeps existing IDs. Let a newer inbox row through with the protected names.
        let incoming = Dictionary(rows.map { ($0.id, $0.updatedAt) }, uniquingKeysWith: max)
        conversations = conversations.filter { row in
            guard let change = changedRostersDuringInboxLoad[row.id] else { return !replacing }
            guard case .active = change else { return false }
            return incoming[row.id].map { row.updatedAt > $0 } ?? true
        }
    }

    func removeConversationFromInbox(conversationId: String) {
        conversations.removeAll { $0.id == conversationId }
    }

    func vouchaError(from error: Error) -> VouchaError {
        (error as? VouchaError) ?? .api(statusCode: 0, preconditionCode: nil)
    }
}

extension DirectMessagesViewModel {
    var isCurrentAccount: Bool {
        client.sessionEpoch == accountEpoch
    }

    func sendForAccount<Response: Decodable & Sendable>(_ endpoint: Endpoint) async throws -> Response {
        let value: Response = try await client.send(endpoint, expectedSessionEpoch: accountEpoch)
        guard isCurrentAccount else { throw CancellationError() }
        return value
    }
}
