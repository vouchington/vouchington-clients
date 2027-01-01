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
            ForEach(items) { item in
                VStack(alignment: .leading, spacing: Spacing.sm) {
                    if let note = item.note { Text(verbatim: note) }
                    if let target = NativeUserProfileNavigationTarget.share(item) {
                        Button { onNavigate(target) } label: {
                            Text(verbatim: item.title)
                        }
                        .accessibilityIdentifier("public-profile-share")
                    } else {
                        Text(verbatim: item.title)
                    }
                    Text(item.sharedAt, style: .date).foregroundStyle(.secondary)
                    if viewModel.ownsProfileShares {
                        Button(UiMessages.string(.sharedDeleteShare, locale: nativeUiLocale), role: .destructive) {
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
}
