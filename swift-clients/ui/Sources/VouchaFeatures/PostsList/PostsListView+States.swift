import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

extension PostsListView {
    /// The list reloads when the account or its staff access changes.
    static func reloadIdentity(accountId: String?, isStaffViewer: Bool) -> [String?] {
        [accountId, isStaffViewer ? "staff" : nil]
    }

    var titleKey: UiMessageKey {
        viewModel.scope == .communities
            ? .extractedLibFeedRouteConfigDataCommunityPostsD7b5dd37
            : .nativeSwiftPostsListPosts
    }

    /// The feed switcher, with the Communities feed's title and description.
    @ViewBuilder
    var scopeHeader: some View {
        if let scope = viewModel.scope {
            VStack(spacing: Spacing.xs) {
                scopePicker(selected: scope)
                if scope == .communities {
                    Text(UiMessages.string(titleKey, locale: nativeUiLocale))
                        .font(Typography.headline)
                        .accessibilityAddTraits(.isHeader)
                    Text(UiMessages.string(
                        .extractedLibFeedRouteConfigDataPostsFromCommunitiesYouJoinedBc1ac1e1,
                        locale: nativeUiLocale
                    ))
                    .font(Typography.subheadline)
                    .foregroundStyle(Colors.secondaryLabel)
                    .multilineTextAlignment(.center)
                }
            }
            .padding(.horizontal, Spacing.md)
        }
    }

    private func scopePicker(selected: PostFeedScope) -> some View {
        let label = UiMessages.string(
            .extractedFeedFeedSubFilterTabsFeedFilters57702fa5,
            locale: nativeUiLocale
        )
        let selection = Binding(
            get: { selected },
            set: { scope in Task { await viewModel.select(scope) } }
        )
        return Picker(label, selection: selection) {
            ForEach(PostFeedScope.allCases) { scope in
                Text(UiMessages.string(scope.titleKey, locale: nativeUiLocale)).tag(scope)
            }
        }
        .pickerStyle(.segmented)
        .labelsHidden()
        .accessibilityIdentifier("post-feed-scope-picker")
        .accessibilityLabel(label)
    }

    @ViewBuilder
    func sharerLine(postId: String) -> some View {
        if let name = AccountNamePresentation.name(viewModel.sharerNamesByPostId[postId]) {
            Text(UiMessages.string(
                .message(.nativeSwiftRouteSurfaceSharedByUser, textParameters: ["user": name]),
                locale: nativeUiLocale
            ))
            .font(Typography.caption)
            .foregroundStyle(Colors.secondaryLabel)
            .listRowSeparator(.hidden)
        }
    }

    @ViewBuilder
    var emptyOrLoadingView: some View {
        if viewModel.holdsAnotherAccountsList(than: currentUserId) {
            LoadingView()
        } else {
            switch viewModel.state {
            case .loading:
                LoadingView()
            case let .error(error):
                ErrorStateView(error: error) {
                    await viewModel.refresh()
                }
            case .idle:
                VStack {
                    postFilters
                    LoadingView()
                }
            case .loaded:
                VStack {
                    postFilters
                    endOfListView
                }
            }
        }
    }

    /// An empty list is only empty once the server reports no more pages.
    @ViewBuilder
    private var endOfListView: some View {
        if viewModel.hasMore {
            Button(UiMessages.string(.nativeSwiftCommonLoadMore, locale: nativeUiLocale)) {
                Task { await viewModel.loadNextPage() }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        } else if viewModel.scope == .communities {
            EmptyStateView(
                icon: "person.3",
                title: .message(.extractedFeedFeedPostListPageJoinCommunitiesToSeePostsBf81c6f4),
                actionTitle: .message(.extractedFeedFeedPostListPageBrowseCommunities4f63de11),
                action: onNavigate.map { navigate in { navigate("/communities") } }
            )
        } else {
            EmptyStateView(
                icon: "bubble.left.and.bubble.right",
                title: .message(.nativeSwiftEmptyStateNoPosts),
                message: .message(.nativeSwiftEmptyStateNoPostsMessage)
            )
        }
    }
}
