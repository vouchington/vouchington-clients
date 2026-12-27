import VouchaAPI
import VouchaModels

extension DirectMessagesViewModel {
    var isChangingParticipants: Bool {
        guard let selectedConversationId else { return false }
        return participantMutations[selectedConversationId] != nil
    }

    func addParticipant(userId: String) async {
        guard !userId.isEmpty else { return }
        await changeParticipants { conversationId, generation in
            await self.addParticipant(userId, to: conversationId, generation: generation)
        }
    }

    func removeParticipant(userId: String) async {
        guard !userId.isEmpty else { return }
        await changeParticipants { conversationId, generation in
            await self.removeParticipant(userId, from: conversationId, generation: generation)
        }
    }

    /// Two taps can be admitted before SwiftUI disables the buttons. Send each change only
    /// after the prior roster and its inbox update have finished for this conversation.
    private func changeParticipants(_ change: @escaping @MainActor (String, Int) async -> Void) async {
        guard let id = selectedConversationId else { return }
        let generation = selectionGeneration
        let previous = participantMutations[id]
        let current = Task {
            await previous?.value
            guard selectedConversationId == id, selectionGeneration == generation,
                  isCurrentAccount else { return }
            await change(id, generation)
        }
        participantMutations[id] = current
        await current.value
        if participantMutations[id] == current { participantMutations[id] = nil }
    }

    private func addParticipant(_ userId: String, to conversationId: String, generation: Int) async {
        do {
            let response: ConversationParticipantResponse = try await sendForAccount(
                .addMyMessageConversationParticipant(conversationId: conversationId, userId: userId)
            )
            // Navigation cancels queued actions, but a committed add still belongs to a reopened thread.
            guard isCurrentAccount, selectedConversationId == conversationId else { return }
            participantRevisions[conversationId, default: 0] += 1
            participants = response.participants
            let names = updateRosterNames(conversationId: conversationId)
            await reloadConversationInInbox(conversationId: conversationId, rosterNames: names)
        } catch {
            guard isCurrentAccount, selectedConversationId == conversationId,
                  selectionGeneration == generation else { return }
            threadState = .error(vouchaError(from: error))
        }
    }

    private func removeParticipant(_ userId: String, from conversationId: String, generation: Int) async {
        do {
            let _: EmptyResponse = try await sendForAccount(
                .removeMyMessageConversationParticipant(conversationId: conversationId, userId: userId)
            )
            guard isCurrentAccount else { return }
            participantRevisions[conversationId, default: 0] += 1
            if userId == currentUserId {
                if isLoadingConversations { changedRostersDuringInboxLoad[conversationId] = .left }
                if selectedConversationId == conversationId { clearSelectedConversation() }
                removeConversationFromInbox(conversationId: conversationId)
                return
            }
            guard selectedConversationId == conversationId else { return }
            participants.removeAll { $0.userId == userId }
            _ = updateRosterNames(conversationId: conversationId)
            await reloadConversationInInbox(conversationId: conversationId)
        } catch {
            guard isCurrentAccount, selectedConversationId == conversationId,
                  selectionGeneration == generation else { return }
            threadState = .error(vouchaError(from: error))
        }
    }

    func updatePolicy(_ policy: ConversationParticipantAddPolicy) async {
        guard let conversationId = selectedConversationId else { return }
        do {
            let response: ConversationParticipantPolicyResponse = try await sendForAccount(
                .updateMyMessageConversationParticipantAddPolicy(
                    conversationId: conversationId,
                    policy: policy
                )
            )
            guard isCurrentAccount, selectedConversationId == conversationId else { return }
            participantAddPolicy = response.participantAddPolicy
        } catch {
            guard isCurrentAccount, selectedConversationId == conversationId else { return }
            threadState = .error(vouchaError(from: error))
        }
    }
}

private extension DirectMessagesViewModel {
    func updateRosterNames(conversationId: String) -> [String] {
        let names = otherUsernames(in: participants)
        if isLoadingConversations { changedRostersDuringInboxLoad[conversationId] = .active(names) }
        if let index = conversations.firstIndex(where: { $0.id == conversationId }) {
            conversations[index].participantUsernames = names
        }
        return names
    }

    func otherUsernames(in roster: [ConversationParticipant]) -> [String] {
        roster.filter { $0.userId != currentUserId }.compactMap(\.username).filter { !$0.isEmpty }
    }

    func reloadConversationInInbox(conversationId: String, rosterNames: [String]? = nil) async {
        let generation = selectionGeneration
        let revision = participantRevisions[conversationId]
        do {
            let response: DirectConversationResponse = try await sendForAccount(.myMessageConversation(
                conversationId: conversationId
            ))
            let names: [String]?
            if let rosterNames {
                // The add response contains every active member. A paginated GET could truncate it.
                names = rosterNames
            } else {
                let page: Page<ConversationParticipant> = try await sendForAccount(
                    .myMessageConversationParticipants(conversationId: conversationId)
                )
                let remaining = otherUsernames(in: page.results)
                names = remaining.isEmpty ? response.conversation.participantUsernames : remaining
            }
            guard isCurrentAccount, selectedConversationId == conversationId, selectionGeneration == generation,
                  participantRevisions[conversationId] == revision else { return }
            participantAddPolicy = response.conversation.participantAddPolicy ?? .ownerOnly
            let conversation = response.conversation.withParticipantUsernames(names)
            if let index = conversations.firstIndex(where: { $0.id == conversationId }) {
                if conversations[index].updatedAt > conversation.updatedAt {
                    conversations[index].participantUsernames = names
                } else {
                    conversations[index] = conversation
                }
            } else {
                conversations.insert(conversation, at: 0)
            }
            conversations.sort { $0.updatedAt > $1.updatedAt }
        } catch {
            guard isCurrentAccount, selectedConversationId == conversationId, selectionGeneration == generation,
                  participantRevisions[conversationId] == revision else { return }
            threadState = .error(vouchaError(from: error))
        }
    }
}

extension DirectConversation {
    func withParticipantUsernames(_ participantUsernames: [String]?) -> DirectConversation {
        var updated = self
        updated.participantUsernames = participantUsernames
        return updated
    }
}
