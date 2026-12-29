import SwiftUI
import VouchaDesignSystem

extension NativeRouteDestinationSurface {
    @ViewBuilder
    var postComposeContent: some View {
        if isAdminOnlyPostComposeRoute, !isSignedIn {
            EmptyStateView(
                icon: "person.crop.circle.badge.exclamationmark",
                title: .message(.nativeSwiftEmptyStateSignInRequired),
                message: .message(.nativeSwiftEmptyStateSignInAdminPostsMessage)
            )
        } else if isAdminOnlyPostComposeRoute, !isAdministrator {
            EmptyStateView(
                icon: "lock.shield",
                title: .message(.nativeSwiftEmptyStateAdministratorRequired),
                message: .message(.nativeSwiftEmptyStateAdministratorPostsOnlyMessage)
            )
        } else if let anchorId = followUpAnchorId {
            followUpComposeContent(anchorId: anchorId)
        } else {
            NativePostComposeSurface(
                client: viewModel.client,
                communityIdOrSlug: composeCommunityIdOrSlug,
                initialPostType: NativeRouteSurfaceViewModel.composePostType(for: viewModel.routeMatch?.path),
                isAdministrator: isAdministrator,
                turnstileSiteKey: resolvedTurnstileSiteKey,
                currentUserId: currentUserId, navigate: onNavigateToTargetPath
            )
            .id(currentUserId)
        }
    }

    private var followUpAnchorId: String? {
        guard viewModel.routeMatch?.path == "/experiences/create",
              let anchor = viewModel.routeMatch?.queryItems["follow_up_to"], !anchor.isEmpty
        else { return nil }
        return anchor
    }

    @ViewBuilder
    private func followUpComposeContent(anchorId: String) -> some View {
        if isSignedIn, let client = viewModel.client {
            ExperienceFollowUpSurface(client: client, anchorId: anchorId) { followUp in
                NativePostComposeSurface(
                    client: client,
                    turnstileSiteKey: resolvedTurnstileSiteKey,
                    followUp: followUp,
                    currentUserId: currentUserId, navigate: onNavigateToTargetPath
                )
            }
            .id("\(anchorId)|\(currentUserId ?? "")")
        } else {
            EmptyStateView(
                icon: "person.crop.circle.badge.exclamationmark",
                title: .message(.nativeSwiftEmptyStateSignInRequired),
                message: .message(.nativeAuthSignInToContinue)
            )
        }
    }
}
