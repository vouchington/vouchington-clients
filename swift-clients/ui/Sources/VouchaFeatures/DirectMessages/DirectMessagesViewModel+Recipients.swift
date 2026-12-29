import VouchaLocalization
import VouchaModels

extension DirectMessagesViewModel {
    var recipientIds: [String] {
        participants.compactMap { participant in
            guard participant.removedAt == nil, participant.userId != currentUserId else { return nil }
            return participant.userId
        }
    }

    func handleRejectedReply(_ error: Error, conversationId: String) async {
        let failure = vouchaError(from: error)
        threadState = .error(failure)
        if failure.apiStatusCode == 412 { await reviewRecipients(conversationId) }
    }

    func reviewRecipients(_ id: String, restriction: UiMessageKey? = nil) async {
        let generation = threadLoadGeneration
        threadState = .loading
        await loadParticipants(conversationId: id, generation: generation)
        guard isCurrentAccount, selectedConversationId == id, generation == threadLoadGeneration else { return }
        if case .loading = threadState { threadState = .loaded }
        showRecipientReview(restriction: restriction)
    }

    func showRecipientReview(restriction: UiMessageKey? = nil) {
        participantNotice = restriction ?? (participantLoadFailed
            ? .sharedRequestErrorParticipantRefresh
            : .sharedRequestErrorParticipantChanged)
    }

    func participantRestriction(_ code: String?) -> UiMessageKey? {
        switch code {
        case "CONVERSATION_MESSAGES_REFUSED": .sharedRequestErrorParticipantRefused
        case "CONVERSATION_PARTICIPANT_BLOCKED": .sharedRequestErrorParticipantBlocked
        case "CONVERSATION_PARTICIPANT_LIMIT": .sharedRequestErrorParticipantLimit
        default: nil
        }
    }
}
