import VouchaAPI
import VouchaModels

extension DirectMessagesViewModel {
    func addParticipant(userId: String) async {
        guard let conversationId = selectedConversationId, !userId.isEmpty else { return }
        let generation = threadLoadGeneration
        do {
            let response: ConversationParticipantResponse = try await client.send(
                .addMyMessageConversationParticipant(conversationId: conversationId, userId: userId)
            )
            guard selectedConversationId == conversationId, threadLoadGeneration == generation else { return }
            participantRevision += 1
            participants = response.participants
            let names = otherUsernames(in: response.participants)
            if let index = conversations.firstIndex(where: { $0.id == conversationId }) {
                conversations[index].participantUsernames = names
            }
            await reloadConversationInInbox(conversationId: conversationId, rosterNames: names)
        } catch {
            guard selectedConversationId == conversationId, threadLoadGeneration == generation else { return }
            threadState = .error(vouchaError(from: error))
        }
    }

    func removeParticipant(userId: String) async {
        guard let conversationId = selectedConversationId, !userId.isEmpty else { return }
        do {
            let _: EmptyResponse = try await client.send(
                .removeMyMessageConversationParticipant(conversationId: conversationId, userId: userId)
            )
            guard selectedConversationId == conversationId else { return }
            if userId == currentUserId {
                clearSelectedConversation()
                removeConversationFromInbox(conversationId: conversationId)
                return
            }
            participantRevision += 1
            participants.removeAll { $0.userId == userId }
            await reloadConversationInInbox(conversationId: conversationId)
        } catch {
            guard selectedConversationId == conversationId else { return }
            threadState = .error(vouchaError(from: error))
        }
    }

    func updatePolicy(_ policy: ConversationParticipantAddPolicy) async {
        guard let conversationId = selectedConversationId else { return }
        do {
            let response: ConversationParticipantPolicyResponse = try await client.send(
                .updateMyMessageConversationParticipantAddPolicy(
                    conversationId: conversationId,
                    policy: policy
                )
            )
            guard selectedConversationId == conversationId else { return }
            participantAddPolicy = response.participantAddPolicy
        } catch {
            guard selectedConversationId == conversationId else { return }
            threadState = .error(vouchaError(from: error))
        }
    }
}

private extension DirectMessagesViewModel {
    func otherUsernames(in roster: [ConversationParticipant]) -> [String] {
        roster.filter { $0.userId != currentUserId }.compactMap(\.username).filter { !$0.isEmpty }
    }

    func reloadConversationInInbox(conversationId: String, rosterNames: [String]? = nil) async {
        let generation = threadLoadGeneration
        let revision = participantRevision
        do {
            let response: DirectConversationResponse = try await client.send(.myMessageConversation(
                conversationId: conversationId
            ))
            let names: [String]?
            if let rosterNames {
                // The add response contains every active member. A paginated GET could truncate it.
                names = rosterNames
            } else {
                let page: Page<ConversationParticipant> = try await client.send(
                    .myMessageConversationParticipants(conversationId: conversationId)
                )
                let remaining = otherUsernames(in: page.results)
                names = remaining.isEmpty ? response.conversation.participantUsernames : remaining
            }
            guard selectedConversationId == conversationId, threadLoadGeneration == generation,
                  participantRevision == revision else { return }
            participantAddPolicy = response.conversation.participantAddPolicy ?? .ownerOnly
            let conversation = response.conversation.withParticipantUsernames(names)
            if let index = conversations.firstIndex(where: { $0.id == conversationId }) {
                conversations[index] = conversation
            } else {
                conversations.insert(conversation, at: 0)
            }
            conversations.sort { $0.updatedAt > $1.updatedAt }
        } catch {
            guard selectedConversationId == conversationId, threadLoadGeneration == generation,
                  participantRevision == revision else { return }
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
