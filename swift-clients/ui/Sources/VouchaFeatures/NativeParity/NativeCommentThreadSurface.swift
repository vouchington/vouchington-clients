import SwiftUI
import VouchaAPI
import VouchaCore

struct NativeCommentThreadSurface: View {
    @Environment(\.locale)
    var nativeUiLocale
    @Environment(\.postReadViewer)
    var postReadViewer
    let client: APIClient?
    let routeMatch: NativeRouteMatch?
    let currentUserId: String?
    let isSignedIn: Bool
    let fediverseEnabled: Bool
    let canCreateVote: Bool
    let hideDownCount: Bool
    let turnstileSiteKey: String?
    let showSignIn: () -> Void
    let isStaffViewer: Bool
    let isAdministrator: Bool
    let onNavigate: (String) -> Void
    @State
    var viewModel: NativeCommentThreadViewModel
    @State
    var composer: NativeCommentThreadComposerState?
    @State
    var showingTurnstile = false

    var imageConfig: AppConfig {
        guard let client else { return .shared }
        return AppConfig(baseURL: client.baseURL, imageBaseURL: client.imageBaseURL)
    }

    var showingTurnstileBinding: Binding<Bool> {
        Binding(
            get: { showingTurnstile },
            set: { showingTurnstile = $0 }
        )
    }

    init(
        client: APIClient?,
        routeMatch: NativeRouteMatch?,
        currentUserId: String? = nil,
        isSignedIn: Bool,
        fediverseEnabled: Bool = false,
        canCreateVote: Bool = true,
        hideDownCount: Bool = false,
        turnstileSiteKey: String? = nil,
        composer: NativeCommentThreadComposerState? = nil,
        isStaffViewer: Bool = false,
        isAdministrator: Bool = false,
        onNavigate: @escaping (String) -> Void = { _ in },
        showSignIn: @escaping () -> Void
    ) {
        self.client = client
        self.routeMatch = routeMatch
        self.currentUserId = currentUserId
        self.isSignedIn = isSignedIn
        self.fediverseEnabled = fediverseEnabled
        self.canCreateVote = canCreateVote
        self.hideDownCount = hideDownCount
        self.turnstileSiteKey = turnstileSiteKey
        self.showSignIn = showSignIn
        self.isStaffViewer = isStaffViewer
        self.isAdministrator = isAdministrator
        self.onNavigate = onNavigate
        _composer = State(initialValue: composer)
        _viewModel = State(
            initialValue: NativeCommentThreadViewModel(
                client: client,
                rootPostId: routeMatch?.param("id") ?? routeMatch?.path.routeLastSegment ?? "",
                currentUserId: currentUserId,
                isSignedIn: isSignedIn
            )
        )
    }
}
