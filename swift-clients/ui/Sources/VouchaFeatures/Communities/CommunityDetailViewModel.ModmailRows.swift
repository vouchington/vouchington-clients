import VouchaAPI
import VouchaLocalization
import VouchaModels

extension CommunityDetailViewModel {
    func loadModmailRows(client: APIClient) async throws -> [NativeRouteDestinationRow] {
        let revision = communityLoadRevision
        if let modmailThreadId {
            do {
                let response: CommunityModmailMessagesResponse = try await client.send(
                    .communityModmailMessages(idOrSlug: slug, conversationId: modmailThreadId, limit: 25)
                )
                guard revision == communityLoadRevision else { return [] }
                await loadModmailThreadHeader(client: client, threadId: modmailThreadId)
                guard revision == communityLoadRevision, modmailPrimaryLoadRevision != revision else { return [] }
                return modmailMessageRows(response)
            } catch where modmailPrimaryLoadRevision == revision {
                return []
            }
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
    private func loadModmailThreadHeader(client: APIClient, threadId: String) async {
        let revision = modmailLoadRevision
        let response: CommunityModmailThreadResponse? = try? await client.send(
            .communityModmailThread(idOrSlug: slug, conversationId: threadId)
        )
        guard let thread = response?.thread, modmailLoadRevision == revision else { return }
        resolvedModmailId = thread.resolvedAt == nil ? nil : threadId
        modmailThreadHeader = CommunityModmailPresentation.header(
            thread,
            isModerator: canViewRawModerationAnalytics
        )
    }
}
