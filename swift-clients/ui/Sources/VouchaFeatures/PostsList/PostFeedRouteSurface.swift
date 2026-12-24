import SwiftUI
import VouchaAPI

/// The post feed opened from a link, with the linked option selected.
struct PostFeedRouteSurface: View {
    @State
    private var viewModel: PostsListViewModel
    private let isSignedIn: Bool
    private let canVote: Bool
    private let currentUserId: String?
    private let hideDownCount: Bool
    private let isStaffViewer: Bool
    private let showSignIn: () -> Void
    private let onNavigate: (String) -> Void

    init(
        client: APIClient,
        routePath: String?,
        isSignedIn: Bool,
        canVote: Bool,
        currentUserId: String?,
        hideDownCount: Bool,
        isStaffViewer: Bool,
        showSignIn: @escaping () -> Void,
        onNavigate: @escaping (String) -> Void
    ) {
        _viewModel = State(initialValue: PostsListViewModel(
            client: client,
            feedType: PostFeedScope(routePath: routePath).rawValue
        ))
        self.isSignedIn = isSignedIn
        self.canVote = canVote
        self.currentUserId = currentUserId
        self.hideDownCount = hideDownCount
        self.isStaffViewer = isStaffViewer
        self.showSignIn = showSignIn
        self.onNavigate = onNavigate
    }

    var body: some View {
        PostsListView(
            viewModel: viewModel,
            isSignedIn: isSignedIn,
            canVote: canVote,
            currentUserId: currentUserId,
            hideDownCount: hideDownCount,
            showSignIn: showSignIn,
            isStaffViewer: isStaffViewer,
            onNavigate: onNavigate
        )
    }
}
