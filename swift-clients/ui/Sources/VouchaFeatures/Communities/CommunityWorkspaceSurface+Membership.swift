import SwiftUI

extension CommunityWorkspaceSurface {
    @ViewBuilder
    var membershipAndTabs: some View {
        CommunityActionRow(
            viewModel: viewModel, isSignedIn: isSignedIn, showSignIn: showSignIn, onNavigate: onNavigate
        )
        if isSignedIn, let client = viewModel.client, let viewer = viewModel.currentUserId,
           let community = viewModel.communityDetail?.community, let kind = community.listType {
            CommunityNewsButton(model: CommunityNewsBookmark(
                client: client,
                viewer: viewer,
                id: community.id,
                kind: kind
            ))
            .id("\(viewer)|\(client.sessionEpoch)|\(community.id)|\(kind.rawValue)")
        }
        CommunityTabControls(viewModel: viewModel, isSignedIn: isSignedIn, showSignIn: showSignIn)
    }
}
