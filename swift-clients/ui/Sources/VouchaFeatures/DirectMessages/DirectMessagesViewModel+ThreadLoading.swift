import VouchaAPI
import VouchaModels

@MainActor
extension DirectMessagesViewModel {
    func clearSelectedConversation() {
        selectedConversationId = nil
        messages = []
        participants = []
        participantLoadFailed = false
        clearParticipantSearch()
        participantAddPolicy = .ownerOnly
        messageCursor = nil
        hasMoreMessages = true
        threadState = .idle
    }

    public func loadThread(conversationId: String) async {
        threadLoadGeneration += 1
        let generation = threadLoadGeneration
        guard isCurrentAccount else { return }
        if selectedConversationId != conversationId { participants = [] }
        selectedConversationId = conversationId
        needsThreadRefresh = false
        messages = []
        participantLoadFailed = false
        clearParticipantSearch()
        participantAddPolicy = .ownerOnly
        messageCursor = nil
        hasMoreMessages = true
        await loadThreadData(conversationId: conversationId, generation: generation)
    }

    public func loadMoreMessages() async {
        guard let selectedConversationId, hasMoreMessages, let cursor = messageCursor else { return }
        if case .loading = threadState {
            return
        }
        let generation = threadLoadGeneration
        let requestKey = "\(generation)|\(selectedConversationId)|\(cursor)"
        guard !loadingMoreMessageRequestKeys.contains(requestKey) else { return }
        loadingMoreMessageRequestKeys.insert(requestKey)
        defer { loadingMoreMessageRequestKeys.remove(requestKey) }
        await loadMessagePage(conversationId: selectedConversationId, cursor: cursor, generation: generation)
    }

    func loadThreadData(conversationId: String, generation: Int, primary: Bool = false) async {
        threadState = .loading
        async let messageLoad: Void = loadMessagePage(
            conversationId: conversationId,
            cursor: nil,
            generation: generation,
            primary: primary
        )
        async let participantLoad: Void = loadParticipants(conversationId: conversationId, generation: generation)
        async let conversationLoad = loadConversation(conversationId: conversationId, generation: generation)
        _ = await (messageLoad, participantLoad, conversationLoad)
        guard isCurrentAccount, selectedConversationId == conversationId,
              threadLoadGeneration == generation else { return }
        if case .error = threadState {
            return
        }
        threadState = .loaded
    }

    func refreshLatestMessages() async {
        guard isCurrentAccount, let id = selectedConversationId else { return }
        let generation = threadLoadGeneration
        threadState = .loading
        needsThreadRefresh = false
        await loadMessagePage(conversationId: id, cursor: nil, generation: generation, primary: true)
        guard isCurrentAccount, selectedConversationId == id, generation == threadLoadGeneration else { return }
        if case .loading = threadState { threadState = .loaded }
    }

    func loadMessagePage(conversationId: String, cursor: String?, generation: Int, primary: Bool = false) async {
        if primary { messagePageRevision += 1 }
        let revision = messagePageRevision
        do {
            let page: Page<DirectMessage> = try await sendForAccount(.myMessageConversationMessages(
                conversationId: conversationId,
                after: cursor,
                primary: primary
            ))
            guard isCurrentAccount, selectedConversationId == conversationId,
                  threadLoadGeneration == generation,
                  messagePageRevision == revision, primary || messageCursor == cursor
            else { return }
            if cursor == nil {
                needsThreadRefresh = false
                messages = page.results
            } else {
                var seenIds = Set(messages.map(\.id))
                let olderMessages = page.results.filter { seenIds.insert($0.id).inserted }
                messages = olderMessages + messages
            }
            messageCursor = page.pageInfo.endCursor
            hasMoreMessages = page.pageInfo.hasNextPage
        } catch {
            guard isCurrentAccount, selectedConversationId == conversationId,
                  threadLoadGeneration == generation,
                  messagePageRevision == revision, primary || messageCursor == cursor
            else { return }
            if primary {
                needsThreadRefresh = true
            } else if cursor == nil {
                threadState = .error(vouchaError(from: error))
            }
        }
    }

    func loadParticipants(conversationId: String, generation: Int, refreshInbox: Bool = false) async {
        let revision = participantRevisions[conversationId]
        participantLoadFailed = false
        do {
            let roster = try await fetchParticipantRoster(conversationId: conversationId)
            guard isCurrentAccount, selectedConversationId == conversationId, threadLoadGeneration == generation,
                  participantRevisions[conversationId] == revision else { return }
            participants = roster.filter { $0.removedAt == nil }
            if refreshInbox {
                let names = updateRosterNames(conversationId: conversationId)
                await reloadConversationInInbox(conversationId: conversationId, rosterNames: names)
            }
        } catch {
            guard isCurrentAccount, selectedConversationId == conversationId, threadLoadGeneration == generation,
                  participantRevisions[conversationId] == revision else { return }
            participantLoadFailed = true
            threadState = .error(vouchaError(from: error))
        }
    }

    func retryParticipants() async {
        guard participantLoadFailed, let id = selectedConversationId, isCurrentAccount else { return }
        let generation = threadLoadGeneration
        threadState = .loading
        await loadParticipants(conversationId: id, generation: generation, refreshInbox: true)
        guard isCurrentAccount, selectedConversationId == id, threadLoadGeneration == generation else { return }
        if participantNotice == .sharedRequestErrorParticipantRefresh { showRecipientReview() }
        if case .loading = threadState { threadState = .loaded }
    }

    func fetchParticipantRoster(conversationId: String) async throws -> [ConversationParticipant] {
        var result = [ConversationParticipant]()
        var positions = [String: Int]()
        var cursors = Set<String>()
        var after: String?
        // Messaging bounds a conversation to 50 participant rows, even with one row per page.
        for _ in 0 ..< 50 {
            try Task.checkCancellation()
            let page: Page<ConversationParticipant> = try await sendForAccount(
                .myMessageConversationParticipants(conversationId: conversationId, after: after)
            )
            // An overlapping page can withdraw an avatar. Keep the position but refresh the row.
            for participant in page.results {
                if let position = positions[participant.id] {
                    result[position] = participant
                } else {
                    positions[participant.id] = result.count
                    result.append(participant)
                }
            }
            guard page.pageInfo.hasNextPage else { return result }
            guard let next = page.pageInfo.endCursor, !next.isEmpty, cursors.insert(next).inserted else { break }
            after = next
        }
        throw ParticipantRosterError.brokenCursor
    }

    func loadConversation(conversationId: String, generation: Int) async {
        do {
            let response: DirectConversationResponse = try await sendForAccount(.myMessageConversation(
                conversationId: conversationId
            ))
            guard isCurrentAccount, selectedConversationId == conversationId,
                  threadLoadGeneration == generation else { return }
            participantAddPolicy = response.conversation.participantAddPolicy ?? .ownerOnly
        } catch {
            guard isCurrentAccount, selectedConversationId == conversationId,
                  threadLoadGeneration == generation else { return }
            threadState = .error(vouchaError(from: error))
        }
    }
}

private enum ParticipantRosterError: Error {
    case brokenCursor
}
