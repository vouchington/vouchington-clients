import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct FollowedListsSection: View {
    @Environment(\.locale)
    private var locale
    @State
    private var showing: UserList?
    let model: FollowedLists

    var body: some View {
        let pages = model.pages
        if model.session.isCurrent,
           showing != nil || !pages.items.isEmpty || pages.hasMore || pages.lastError != nil {
            Text(UiMessages.string(.extractedListsMyListsListsYouFollow, locale: locale))
                .font(.headline)
            FollowedListFeedSection(lists: model)
            LazyVStack(alignment: .leading, spacing: Spacing.sm) {
                ForEach(pages.items) { row in
                    if let list = row.list {
                        Button { showing = list } label: {
                            ListsSummaryRow(list: list, isSelected: false)
                        }
                        .buttonStyle(.plain)
                        .disabled(model.removing.contains(row.id))
                    }
                    if model.canUnfollow {
                        Button(unfollowTitle(row)) { Task { await model.unfollow(row.id) } }
                            .disabled(model.removing.contains(row.id))
                        if model.removalFailures.contains(row.id) {
                            Text(UiMessages.string(.nativeSwiftCommunityStatusActionFailed, locale: locale))
                        }
                    }
                }
                HybridPaginationControl(
                    hasMore: pages.hasMore, isLoading: pages.isLoading, hasError: pages.lastError != nil,
                    automaticLoadingPaused: pages.needsManualContinuation
                ) { await model.loadMore() }
            }
            .sheet(item: $showing) { list in
                detail(for: list)
            }
            Text(UiMessages.string(.extractedListsMyListsYourLists, locale: locale))
                .font(.headline)
        }
    }

    func detail(for list: UserList) -> PublicSearchListView {
        PublicSearchListView(client: model.session.client, list: NativeRouteDestinationRow(
            id: list.id, icon: "list.bullet", title: .verbatim(list.name), detail: .verbatim("")
        ), viewerId: model.session.viewerId) { [model] following in
            model.applyDetailChange(list, following: following)
        }
    }

    private func unfollowTitle(_ row: FollowedList) -> String {
        if row.list != nil {
            return UiMessages.string(.nativeSwiftHouseholdsBookmarksUnfollow, locale: locale)
        }
        return UiMessages.string(
            .extractedListsMyListsUnfollowUnavailable, parameters: ["number": String(row.number)], locale: locale
        )
    }
}
