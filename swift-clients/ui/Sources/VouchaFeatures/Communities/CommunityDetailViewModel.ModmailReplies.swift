import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension CommunityDetailViewModel {
    @discardableResult
    func sendModmailMessage(conversationId: String, text: String) async -> Bool {
        let id = conversationId.trimmingCharacters(in: .whitespacesAndNewlines)
        let text = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let client, !id.isEmpty, !text.isEmpty, state != .loading, resolvedModmailId != id else { return false }
        let epoch = client.sessionEpoch
        let revision = communityLoadRevision
        let key = replyAttempts.key(for: id, text: text, sessionEpoch: epoch)
        state = .loading
        do {
            let _: EmptyResponse = try await client.send(
                .sendCommunityModmailMessage(idOrSlug: slug, conversationId: id, text: text, idempotencyKey: key),
                expectedSessionEpoch: epoch
            )
            replyAttempts.confirm(key, for: id)
        } catch {
            guard client.sessionEpoch == epoch, revision == communityLoadRevision else { return false }
            if (error as? VouchaError)?.apiStatusCode == 409 {
                let response: CommunityModmailThreadResponse? = try? await client.send(
                    .communityModmailThread(idOrSlug: slug, conversationId: id),
                    expectedSessionEpoch: epoch
                )
                guard client.sessionEpoch == epoch, revision == communityLoadRevision else { return false }
                if response?.thread.resolvedAt != nil {
                    resolvedModmailId = id
                    statusMessage = UiMessage(.nativeSwiftCommunityStatusResolvedThread)
                    await refreshModmailMessages(id: id, epoch: epoch)
                    return false
                }
            }
            state = .error(UiMessage(.nativeSwiftCommunityStatusActionFailed))
            return false
        }
        guard client.sessionEpoch == epoch else { return false }
        // A reload can supersede the read, but the submitted draft was still sent.
        if revision != communityLoadRevision {
            if selectedTab == .modmail {
                statusMessage = UiMessage(.nativeSwiftCommunityStatusSentModmailMessage)
            }
            return true
        }
        statusMessage = UiMessage(.nativeSwiftCommunityStatusSentModmailMessage)
        await refreshModmailMessages(id: id, epoch: epoch)
        return true
    }

    func retryModmailRefresh() async {
        guard let pendingModmailRefresh, state != .loading else { return }
        await refreshModmailMessages(id: pendingModmailRefresh.id, epoch: pendingModmailRefresh.epoch)
    }

    private func refreshModmailMessages(id: String, epoch: UInt64) async {
        guard let client, client.sessionEpoch == epoch else { return }
        let revision = communityLoadRevision
        pendingModmailRefresh = nil
        state = .loading
        do {
            let response: CommunityModmailMessagesResponse = try await client.send(
                .communityModmailMessages(idOrSlug: slug, conversationId: id, limit: 25, primary: true),
                expectedSessionEpoch: epoch
            )
            guard client.sessionEpoch == epoch, revision == communityLoadRevision else { return }
            if modmailThreadId == id, selectedTab == .modmail {
                modmailPageRequestRevision += 1
                finishModmailPagination()
                succeedModmailPagination()
                summary.rows = modmailMessageRows(response)
            } else if modmailThreadId == nil, selectedTab == .modmail {
                await load(preservingResolvedModmail: resolvedModmailId)
                return
            }
        } catch {
            guard client.sessionEpoch == epoch, revision == communityLoadRevision else { return }
            pendingModmailRefresh = (id, epoch)
        }
        state = .loaded
    }
}
