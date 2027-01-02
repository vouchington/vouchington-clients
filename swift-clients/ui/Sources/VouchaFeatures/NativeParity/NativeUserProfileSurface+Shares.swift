import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

extension NativeUserProfileSurface {
    @ViewBuilder
    var sharedFeedLink: some View {
        if let url = viewModel.publicShareFeed {
            Link(UiMessages.string(.nativeSwiftRouteSurfaceRssFeed, locale: nativeUiLocale), destination: url)
                .accessibilityIdentifier("public-profile-shared-rss")
        }
    }

    @ViewBuilder
    func sharedRows(_ items: [UserProfileShare]) -> some View {
        if currentUserId == viewModel.currentUserId, isSignedIn == viewModel.isSignedIn,
           viewModel.userProfile.shareEpoch == viewModel.client?.sessionEpoch {
            if viewModel.userProfile.withdrawalFailed {
                Text(UiMessages.string(.nativeCommonSomethingWentWrong, locale: nativeUiLocale))
                    .foregroundStyle(Colors.negativeVote)
            }
            if items.contains(where: { $0.card != nil }) {
                ReadingCardPicker(mode: $shareMode)
            }
            ForEach(items) { item in
                VStack(alignment: .leading, spacing: Spacing.sm) {
                    if let note = item.note { Text(verbatim: note) }
                    if let source = item.source {
                        shareSource(source, card: item.card)
                    } else {
                        Text(UiMessages.string(.sharedProfileItemUnavailable, locale: nativeUiLocale))
                    }
                    Text(item.sharedAt, style: .date).foregroundStyle(.secondary)
                    if viewModel.ownsProfileShares {
                        let action: UiMessageKey = item.source == nil ? .sharedProfileRemove : .sharedDeleteShare
                        Button(UiMessages.string(action, locale: nativeUiLocale), role: .destructive) {
                            Task { await viewModel.withdrawProfileShare(item.id) }
                        }
                        .disabled(viewModel.userProfile.withdrawingShareId != nil || viewModel.userProfile
                            .isLoadingMore)
                        .accessibilityIdentifier("public-profile-delete-share")
                    }
                }
            }
        }
    }

    @ViewBuilder
    private func shareSource(_ source: UserProfileShare.Source, card: ReadingCard?) -> some View {
        if let target = NativeUserProfileNavigationTarget.share(source) {
            Button { onNavigate(target) } label: {
                if let card, let client = viewModel.client {
                    ReadingCardView(
                        card: card, mode: shareMode, client: client,
                        viewerId: currentUserId, hideDownCount: hideDownCount, isStaffViewer: isStaffViewer,
                        fallbackTitle: source.title
                    )
                } else {
                    Text(verbatim: source.title)
                }
            }
            .buttonStyle(.plain)
            .accessibilityIdentifier("public-profile-share")
        } else {
            Text(verbatim: source.title)
        }
    }
}
