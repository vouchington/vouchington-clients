import SwiftUI
import VouchaAPI
import VouchaDesignSystem

struct CommunitySurface: View {
    private let client: APIClient?
    private let mode: CommunitySurfaceMode
    private let currentUserId: String?
    private let isSignedIn: Bool
    private let isAdministrator: Bool
    private let isSiteModerator: Bool
    private let showSignIn: () -> Void
    private let onNavigate: (String) -> Void
    private let turnstileSiteKey: String?

    init(
        client: APIClient?,
        routeMatch: NativeRouteMatch?,
        isSignedIn: Bool = true,
        currentUserId: String? = nil,
        isAdministrator: Bool = false,
        isSiteModerator: Bool = false,
        turnstileSiteKey: String?,
        showSignIn: @escaping () -> Void = {},
        onNavigate: @escaping (String) -> Void = { _ in }
    ) {
        self.client = client
        self.currentUserId = currentUserId
        self.isSignedIn = isSignedIn
        self.isAdministrator = isAdministrator
        self.isSiteModerator = isSiteModerator
        self.showSignIn = showSignIn
        self.onNavigate = onNavigate
        mode = CommunitySurfaceMode.mode(for: routeMatch)
        self.turnstileSiteKey = turnstileSiteKey
    }

    private var viewerIdentity: String {
        "\(isSignedIn)|\(isAdministrator)|\(isSiteModerator)|\(currentUserId ?? "")"
    }

    var body: some View {
        switch mode {
        case .browse:
            CommunityBrowseSurface(
                viewModel: CommunityBrowseViewModel(client: client, isSignedIn: isSignedIn),
                isStaffViewer: isAdministrator || isSiteModerator,
                isSignedIn: isSignedIn,
                onNavigate: onNavigate
            )
            .id(viewerIdentity)
        case .create:
            if isSignedIn {
                CommunityCreateSurface(
                    viewModel: CommunityCreateViewModel(client: client),
                    client: client,
                    turnstileSiteKey: turnstileSiteKey
                )
            } else {
                EmptyStateView(
                    icon: "person.crop.circle.badge.plus",
                    title: .message(.nativeSwiftEmptyStateSignInRequired),
                    message: .message(.nativeSwiftEmptyStateSignInCommunityMessage),
                    actionTitle: .message(.nativeSwiftEmptyStateSignIn),
                    action: showSignIn
                )
            }
        case let .invite(code):
            CommunityInviteRedemptionSurface(
                viewModel: CommunityInviteRedemptionViewModel(client: client, code: code),
                isSignedIn: isSignedIn,
                showSignIn: showSignIn
            )
            .id("\(isSignedIn)|\(currentUserId ?? "")|\(code)")
        case let .detail(slug, tab, isApplicationFormRoute, modmailThreadId):
            CommunityWorkspaceSurface(
                viewModel: CommunityDetailViewModel(
                    client: client,
                    slug: slug,
                    initialTab: tab,
                    currentUserId: currentUserId,
                    isAdministrator: isAdministrator,
                    isSiteModerator: isSiteModerator,
                    isApplicationFormRoute: isApplicationFormRoute,
                    modmailThreadId: modmailThreadId
                ),
                isSignedIn: isSignedIn,
                showSignIn: showSignIn,
                onNavigate: onNavigate
            )
            .id(viewerIdentity)
        }
    }
}
