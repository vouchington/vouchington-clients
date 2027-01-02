import SwiftUI
import VouchaDesignSystem

extension NativeRouteDestinationSurface {
    @ViewBuilder
    var destinationContent: some View {
        if viewModel.focusedRssFeedItemId != nil {
            NativeFocusedRssFeedItemSurface(
                viewModel: viewModel,
                playbackController: playbackController,
                currentUserId: currentUserId
            ) {
                if let path = routeMatch?.path { onNavigateToTargetPath(path) }
            }
        } else if let topic = viewModel.topicExperiencesTopic {
            topicExperiencesContent(topic: topic)
        } else if viewModel.topicPostCollection != nil {
            NativeListSurface(viewModel: viewModel, onNavigateToTargetPath: onNavigateToTargetPath)
        } else {
            switch entry.destinationIdentifier {
            case .signIn:
                NativeListSurface(viewModel: viewModel, onNavigateToTargetPath: onNavigateToTargetPath)
            case .landingPages:
                if isOwnerLandingPageManagementRoute {
                    EmptyView()
                } else {
                    VStack {
                        NativeListSurface(viewModel: viewModel)
                        if let page = viewModel.publicLandingPage {
                            NativePublicLandingItemsSurface(
                                page: page, viewModel: viewModel, onNavigate: onNavigateToTargetPath
                            )
                        }
                    }
                }
            case .webSearch, .fediverseSearch:
                NativeSearchSurface(
                    viewModel: viewModel,
                    initialQuery: routeSearchQuery,
                    onNavigateToTargetPath: onNavigateToTargetPath
                )
                .id("\(routeMatch?.path ?? "")?\(routeQuery ?? "")")
            case .referrals:
                NativeReferralLinksManagementView(client: viewModel.client, mode: .fromRoutePath(routeMatch?.path))
            case .growthDashboard:
                GrowthDashboardSurface(client: viewModel.client, initialRange: growthRange)
            case .engineeringQueues, .engineeringPostgresql, .engineeringValkey, .engineeringAiCosts,
                 .engineeringDynamicConfig, .topicImportExport, .sourceImportExport:
                EmptyView()
            case .moderationReviewQueue:
                NativeReviewQueueSurface(viewModel: reviewQueueViewModel)
            case .membershipGrants, .userAdmin:
                EmptyView()
            case .moderationReports:
                ModerationReportsSurface(
                    client: moderationReportsClient,
                    isSignedIn: isSignedIn,
                    viewerTier: moderationReportsViewerTier,
                    currentUserId: currentUserId,
                    onNavigate: onNavigateToTargetPath,
                    showSignIn: showSignIn
                )
                .id(moderationReportsSurfaceIdentity)
                .id(currentUserId)
            case .feedPosts, .feedNews, .feedPodcasts, .feedVideos, .feedReferralLinks,
                 .fediverseInstances, .postsBrowse, .storiesBrowse, .topicsBrowse, .sourcesBrowse, .domainsBrowse,
                 .urlsBrowse, .usersBrowse, .notifications,
                 .lists, .bookmarks, .plans, .moderationCases, .moderationTransparency, .compare,
                 .moderationAppeals,
                 .moderationDisputes, .moderationAdmin:
                if entry.destinationIdentifier == .topicsBrowse, isAdministrator || isSiteModerator, isSignedIn,
                   let currentUserId, let client = viewModel.client {
                    NativePendingTopicClaims(client: client)
                        .id(currentUserId)
                }
                NativeListSurface(viewModel: viewModel, onNavigateToTargetPath: onNavigateToTargetPath)
            case .moderationIntegrity:
                EmptyView()
            case .communitiesBrowse:
                communitySurface
            case .messages:
                messagesDestinationContent
            case .chat:
                EmptyView()
            case .topicRecommendations:
                topicRecommendationContent
            case .postDetail:
                postDetailContent
            case .communityDetail:
                communitySurface
            case .userProfile:
                userProfileContent
            case .rssFeedItemDetail, .topicDetail, .sourceDetail, .domainDetail, .urlDetail:
                detailDestinationContent
            case .postCompose:
                postComposeContent
            case .copyrightNotices:
                NativeCopyrightNoticesSurface(
                    client: viewModel.client,
                    noticeId: routeMatch?.param("id"),
                    onNavigateToTargetPath: onNavigateToTargetPath
                )
                .id(routeMatch?.param("id"))
            case .topicManagement:
                NativeTopicManagementSurface(
                    client: viewModel.client, routeMatch: viewModel.routeMatch, accountId: currentUserId
                )
            case .accountSettings, .profileSettings, .advancedSettings, .notificationSettings:
                NativeSettingsSurface(
                    viewModel: viewModel,
                    nativeOAuthAuthorizationCoordinator: nativeOAuthAuthorizationCoordinator,
                    fediverseEnabled: featureFlags?.effective["fediverse"] == true,
                    focusedSection: entry.destinationIdentifier == .notificationSettings ? .notifications : nil,
                    a11yActivator: notificationA11yActivator,
                    notificationActivationToken: notificationActivationToken,
                    onNavigateToTargetPath: onNavigateToTargetPath,
                    onLogoutRequired: showSignIn
                )
                .id(currentUserId)
            case .household, .paymentCards, .pointValuations, .spendingCategories, .rewardsProgramStatuses,
                 .friendRecommendations:
                EmptyView()
            case nil:
                EmptyStateView(
                    icon: "square.dashed",
                    title: .message(.nativeSwiftEmptyStateNoNativeDestination),
                    message: .message(.nativeSwiftEmptyStateNoNativeDestinationMessage)
                )
            }
        }
    }

    @ViewBuilder
    private func topicExperiencesContent(topic: String) -> some View {
        if let client = viewModel.client {
            NativeTopicExperiencesSurface(
                viewModel: NativeTopicExperiencesViewModel(
                    client: client,
                    timeRange: nativeRouteQueryItems(fromEncodedQuery: routeQuery)["time_range"]
                        .flatMap(PostTimeRange.init(rawValue:)) ?? .allTime,
                    onResolved: { [weak viewModel] id in viewModel?.recordEntityVisit(.topic, id: id) }
                ),
                topic: topic,
                onNavigateToTargetPath: onNavigateToTargetPath,
                filterQueue: viewModel.productQueue
            )
            .environment(\.readerQueue, viewModel.productQueue)
        }
    }
}
