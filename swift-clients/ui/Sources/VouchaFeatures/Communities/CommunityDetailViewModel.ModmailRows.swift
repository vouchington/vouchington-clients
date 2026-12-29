import VouchaAPI
import VouchaLocalization
import VouchaModels

extension CommunityDetailViewModel {
    func loadModmailRows(client: APIClient) async throws -> [NativeRouteDestinationRow] {
        let revision = communityLoadRevision
        if let modmailThreadId {
            let epoch = client.sessionEpoch
            let response: CommunityModmailMessagesResponse?
            do {
                response = try await client.send(
                    .communityModmailMessages(idOrSlug: slug, conversationId: modmailThreadId, limit: 25),
                    expectedSessionEpoch: epoch
                )
            } catch where modmailPrimaryLoadRevision == revision {
                // The primary read owns messages but this load still owns the thread header.
                response = nil
            }
            guard revision == communityLoadRevision, client.sessionEpoch == epoch, !Task.isCancelled else { return [] }
            await loadModmailThreadHeader(client: client, threadId: modmailThreadId, epoch: epoch)
            guard revision == communityLoadRevision, client.sessionEpoch == epoch,
                  modmailPrimaryLoadRevision != revision, let response else { return [] }
            return modmailMessageRows(response)
        }
        modmailThreadPagination.reset()
        guard let request = modmailThreadPagination.beginNextPage() else { return [] }
        let response: CommunityModmailThreadsResponse = try await client.send(
            .communityModmail(idOrSlug: slug, after: request.cursor, limit: 25)
        )
        guard revision == communityLoadRevision else { return [] }
        modmailThreadPagination.complete(
            request,
            items: response.results,
            endCursor: response.pageInfo.endCursor,
            hasNextPage: response.pageInfo.hasNextPage
        )
        modmailRowIds = Set(response.results.map(\.id))
        return response.results.map { modmailInboxEntry($0).row }
    }

    func modmailMessageRows(_ response: CommunityModmailMessagesResponse) -> [NativeRouteDestinationRow] {
        modmailEndCursor = response.pageInfo.endCursor
        modmailRowIds = Set(response.results.map(\.id))
        return response.results.map { message in
            .init(
                icon: "bubble.left.and.text.bubble.right",
                title: message.senderUsername.map { .verbatim("@\($0)") }
                    ?? .message(.nativeSwiftCommunitiesMessage),
                detail: .verbatim(message.bodyText)
            )
        }
    }

    func modmailInboxEntry(_ thread: CommunityModmailThread) -> CommunityModmailInboxEntry {
        CommunityModmailPresentation.inboxEntry(thread, slug: slug)
    }

    /// The inbox entry behind a row, from whichever page delivered its thread.
    func modmailInboxEntry(rowId: String) -> CommunityModmailInboxEntry? {
        guard selectedTab == .modmail, modmailThreadId == nil else { return nil }
        return modmailThreadPagination.items.first { $0.id == rowId }.map(modmailInboxEntry)
    }

    /// A failure leaves the header out and keeps the messages.
    private func loadModmailThreadHeader(client: APIClient, threadId: String, epoch: UInt64) async {
        let revision = modmailLoadRevision
        let response: CommunityModmailThreadResponse? = try? await client.send(
            .communityModmailThread(idOrSlug: slug, conversationId: threadId),
            expectedSessionEpoch: epoch
        )
        guard let thread = response?.thread, modmailLoadRevision == revision,
              client.sessionEpoch == epoch, !Task.isCancelled else { return }
        resolvedModmailId = thread.resolvedAt == nil ? nil : threadId
        modmailThreadHeader = CommunityModmailPresentation.header(
            thread,
            isModerator: canViewRawModerationAnalytics
        )
    }
}
