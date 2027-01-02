import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

struct NativeChatToolResultStatusView: View {
    @Environment(\.locale)
    private var locale
    let ledger: NativeChatMCPReceiptLedger

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.xs) {
            ForEach(ledger.receipts) { receipt in
                VStack(alignment: .leading, spacing: Spacing.xs) {
                    Text(UiMessages.string(
                        receipt.kind == .toolError ? .sharedChatMcpToolErrorReceived : .sharedChatMcpResultReceived,
                        locale: locale
                    ))
                    switch receipt.fact {
                    case let .emailPreferences(preferences):
                        NativeChatEmailPreferencesFactView(preferences: preferences, locale: locale)
                    case let .generalPreferences(preferences):
                        NativeChatGeneralPreferencesFactView(preferences: preferences, locale: locale)
                    case let .profileBio(bio):
                        NativeChatProfileBioFactView(bio: bio, locale: locale)
                    case let .profileLinks(links):
                        NativeChatProfileLinksFactView(links: links, locale: locale)
                    case let .feedPostIds(postIds):
                        NativeChatFeedPostFactView(postIds: postIds, locale: locale)
                    case let .feedRssItemIds(itemIds):
                        NativeChatFeedRssItemFactView(itemIds: itemIds, locale: locale)
                    case let .feedReferralLinks(links):
                        NativeChatFeedReferralLinkFactView(links: links, locale: locale)
                    case let .postSummaries(posts):
                        NativeChatPostSummaryFactView(posts: posts, locale: locale)
                    case let .rssItemSummaries(items):
                        NativeChatRssItemSummaryFactView(items: items, locale: locale)
                    case let .notificationsMarked(count, queued):
                        Text(UiMessages.string(.nativeMcpFactsNotificationsMarkedThisCall, locale: locale))
                        Text(verbatim: UiMessages.number(count, locale: locale))
                        if queued {
                            Text(UiMessages.string(.nativeMcpFactsNotificationsContinuationQueued, locale: locale))
                        }
                    case let .domain(domain):
                        NativeChatDomainFactView(domain: domain, locale: locale)
                    case let .counts(counts):
                        Text(UiMessages.string(counts.heading, locale: locale))
                        ForEach(counts.rows, id: \.label) { row in
                            NativeChatFactRow(
                                label: row.label,
                                value: .message(.nativeSwiftRouteSurfaceNumberValue, numberParameters: [
                                    "value": Double(row.count)
                                ]),
                                locale: locale
                            )
                        }
                    case let .countries(rows):
                        Text(UiMessages.string(.nativeMcpFactsReferenceCountries, locale: locale))
                        Text(verbatim: UiMessages.string(.protocolValue(rows.joined(separator: ", ")), locale: locale))
                    case let .currencies(rows):
                        Text(UiMessages.string(.nativeMcpFactsReferenceCurrencies, locale: locale))
                        Text(verbatim: UiMessages.string(.protocolValue(rows.joined(separator: ", ")), locale: locale))
                    case let .unreadNotifications(count, capped):
                        Text(UiMessages.string(.nativeMcpFactsNotificationsUnread, locale: locale))
                        Text(verbatim: UiMessages.cappedNumber(Double(count), capped: capped, locale: locale))
                    case let .financialProfile(profile):
                        NativeChatFinancialProfileFactView(profile: profile, locale: locale)
                    case .notificationRead:
                        Text(UiMessages.string(.nativeMcpFactsNotificationsRead, locale: locale))
                    case .notificationDeletionQueued:
                        Text(UiMessages.string(.nativeMcpFactsNotificationsDeletionQueued, locale: locale))
                    case let .bookmark(bookmark):
                        NativeChatBookmarkFactView(bookmark: bookmark, locale: locale)
                    case let .copyrightNotices(notices):
                        NativeChatCopyrightNoticesFactView(notices: notices, locale: locale)
                    case let .repeatInfringers(accounts):
                        NativeChatRepeatInfringersFactView(accounts: accounts, locale: locale)
                    case nil:
                        EmptyView()
                    }
                }
            }
            if ledger.continuation == .contextStopped {
                Text(UiMessages.string(.sharedChatMcpModelContextStopped, locale: locale))
            } else if ledger.continuation == .processingStopped || ledger.continuation == .cancelled {
                Text(UiMessages.string(.sharedChatMcpModelProcessingStopped, locale: locale))
            }
            Text(UiMessages.string(.sharedChatMcpResultNotSaved, locale: locale))
                .foregroundStyle(Colors.secondaryLabel)
        }
        .font(Typography.caption)
        .accessibilityIdentifier("native-chat-tool-result-status")
    }
}

extension NativeChatSurface {
    @ViewBuilder
    func toolResultStatus(viewModel: NativeChatViewModel, messageId: String) -> some View {
        if let ledger = viewModel.mcpReceiptLedger,
           !ledger.receipts.isEmpty, ledger.displayUserMessageId == messageId {
            NativeChatToolResultStatusView(ledger: ledger)
                .readerActivity(client: currentUserId == nil ? nil : viewModel.client)
        }
    }
}
