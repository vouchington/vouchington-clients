import SwiftUI

extension CommunityWorkspaceSurface {
    @ViewBuilder
    var membershipAndTabs: some View {
        CommunityActionRow(
            viewModel: viewModel, isSignedIn: isSignedIn, showSignIn: showSignIn, onNavigate: onNavigate
        )
        CommunityTabControls(viewModel: viewModel, isSignedIn: isSignedIn, showSignIn: showSignIn)
    }
}
