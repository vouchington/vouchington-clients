import Foundation
import VouchaAPI
import VouchaModels

@MainActor
public extension DirectMessagesViewModel {
    func createConversation(userIds: [String], text: String) async -> CreateConversationResult {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !userIds.isEmpty, !trimmed.isEmpty else { return .ignored }
        guard !isCreatingConversation else { return .ignored }
        isCreatingConversation = true
        defer { isCreatingConversation = false }
        state = .loading
        var createdConversationId: String?
        do {
            let response: DirectConversationResponse = try await sendForAccount(
                .createMyMessageConversation(userIds: userIds)
            )
            guard isCurrentAccount else { return .ignored }
            selectedConversationId = response.conversation.id
            createdConversationId = response.conversation.id
            let message = try await sendReply(
                conversationId: response.conversation.id, text: trimmed, recipients: userIds
            )
            let createdMessage = message.message.withLocalSenderLabel(currentUserId: currentUserId)
            clearParticipantSearch()
            await reloadInbox()
            if shouldUpsertConversationFallback(conversationId: response.conversation.id) {
                await upsertConversationFallbackInInbox(response.conversation)
            }
            guard isCurrentAccount, selectedConversationId == response.conversation.id else {
                return .created
            }
            messages = [createdMessage]
            messageCursor = nil
            hasMoreMessages = true
            threadLoadGeneration += 1
            await loadThreadData(
                conversationId: response.conversation.id, generation: threadLoadGeneration, primary: true
            )
            if case .error = state {
                return .created
            }
            state = .loaded
            return .created
        } catch {
            guard isCurrentAccount else { return .ignored }
            if let createdConversationId,
               selectedConversationId == createdConversationId {
                await loadCreatedConversationThreadAfterSendFailure(conversationId: createdConversationId)
                if selectedConversationId == createdConversationId, vouchaError(from: error).apiStatusCode == 412 {
                    showRecipientReview()
                }
            }
            state = .error(vouchaError(from: error))
            return .failed(createdConversationId: createdConversationId)
        }
    }

    func sendMessage(text: String, expectedRecipientIds: [String]? = nil) async -> Bool {
        guard isCurrentAccount, let requestConversationId = selectedConversationId else { return false }
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty, !participantLoadFailed else { return false }
        if case .loading = threadState {
            return false
        }
        let optimistic = DirectMessage.optimistic(
            conversationId: requestConversationId,
            bodyText: trimmed,
            createdById: currentUserId
        )
        messages.append(optimistic)
        do {
            let response = try await sendReply(
                conversationId: requestConversationId, text: trimmed, recipients: expectedRecipientIds ?? recipientIds
            )
            guard isCurrentAccount else { return false }
            if selectedConversationId == requestConversationId {
                confirmMessage(response.message, replacing: optimistic)
            }
            let revision = participantRevisions[requestConversationId]
            await reloadInbox()
            if revision == participantRevisions[requestConversationId],
               shouldUpsertConversationFallback(conversationId: requestConversationId),
               let conversation = try? await loadConversationFallback(conversationId: requestConversationId),
               revision == participantRevisions[requestConversationId] {
                upsertConversationFallbackRowInInbox(conversation)
            }
            guard isCurrentAccount else { return false }
            if selectedConversationId == requestConversationId {
                await refreshLatestMessages()
            }
            return true
        } catch {
            guard isCurrentAccount, selectedConversationId == requestConversationId else { return false }
            messages.removeAll { $0.id == optimistic.id }
            await handleRejectedReply(error, conversationId: requestConversationId)
            return false
        }
    }
}

private extension DirectMessagesViewModel {
    func sendReply(conversationId: String, text: String, recipients: [String]) async throws -> DirectMessageResponse {
        let key = replyAttempts.key(for: conversationId, text: text, sessionEpoch: client.sessionEpoch)
        let response: DirectMessageResponse = try await sendForAccount(.sendMyMessageConversationMessage(
            conversationId: conversationId,
            text: text,
            expectedRecipientIds: recipients,
            idempotencyKey: key
        ))
        if selectedConversationId == conversationId { participantNotice = nil }
        replyAttempts.confirm(key, for: conversationId)
        return response
    }

    func confirmMessage(_ sent: DirectMessage, replacing optimistic: DirectMessage) {
        let message = sent.withLocalSenderLabel(currentUserId: currentUserId)
        if messages.contains(where: { $0.id == message.id }) {
            messages.removeAll { $0.id == optimistic.id }
        } else if let index = messages.firstIndex(where: { $0.id == optimistic.id }) {
            messages[index] = message
        } else {
            messages.append(message)
        }
    }

    func loadCreatedConversationThreadAfterSendFailure(conversationId: String) async {
        threadLoadGeneration += 1
        let generation = threadLoadGeneration
        if let conversation = try? await loadConversationFallback(conversationId: conversationId) {
            upsertConversationFallbackRowInInbox(conversation)
        }
        guard selectedConversationId == conversationId else { return }
        await loadThreadData(conversationId: conversationId, generation: generation)
    }

    func shouldUpsertConversationFallback(conversationId: String) -> Bool {
        if case .error = state {
            return true
        }
        return !conversations.contains(where: { $0.id == conversationId })
    }

    func upsertConversationFallbackInInbox(_ conversation: DirectConversation) async {
        if let hydrated = try? await loadConversationFallback(conversationId: conversation.id) {
            upsertConversationFallbackRowInInbox(hydrated)
            return
        }
        upsertConversationFallbackRowInInbox(conversation)
    }

    func upsertConversationFallbackRowInInbox(_ conversation: DirectConversation) {
        guard isCurrentAccount else { return }
        conversations.removeAll { $0.id == conversation.id }
        conversations.insert(conversation, at: 0)
    }

    func loadConversationFallback(conversationId: String) async throws -> DirectConversation {
        async let conversationResponse: DirectConversationResponse = sendForAccount(.myMessageConversation(
            conversationId: conversationId
        ))
        async let roster = fetchParticipantRoster(conversationId: conversationId)
        let (conversation, participants) = try await (conversationResponse.conversation, roster)
        let participantUsernames = participants
            .filter { $0.userId != currentUserId }
            .compactMap(\.username)
            .filter { !$0.isEmpty }
        return conversation.withParticipantUsernames(
            participantUsernames.isEmpty ? conversation.participantUsernames : participantUsernames
        )
    }
}

private extension DirectMessage {
    func withLocalSenderLabel(currentUserId: String?) -> DirectMessage {
        guard senderUsername == nil, createdById == currentUserId else {
            return self
        }
        return DirectMessage(
            id: id,
            conversationId: conversationId,
            bodyText: bodyText,
            createdById: createdById,
            senderUsername: "You",
            createdAt: createdAt,
            updatedAt: updatedAt,
            deletedAt: deletedAt
        )
    }
}

public enum CreateConversationResult: Equatable, Sendable {
    case created
    case ignored
    case failed(createdConversationId: String?)
}
