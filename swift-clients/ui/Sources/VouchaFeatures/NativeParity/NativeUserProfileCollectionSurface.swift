import SwiftUI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

extension NativeUserProfileSurface {
    var profileImageConfig: AppConfig {
        guard let client = viewModel.client else { return .shared }
        return AppConfig(baseURL: client.baseURL, imageBaseURL: client.imageBaseURL)
    }

    @ViewBuilder
    var scopedCollection: some View {
        switch viewModel.state {
        case .loading where viewModel.userProfile.collection.isEmpty:
            ProgressView().frame(maxWidth: .infinity)
        case let .error(error):
            ErrorStateView(error: error) { await viewModel.load() }
        default:
            if viewModel.userProfile.collection.isEmpty, !viewModel.userProfile.pagination.hasMore {
                EmptyStateView(
                    icon: "square.stack.3d.down.right",
                    title: .message(currentScope?.emptyTitle ?? .nativeSwiftEmptyStateNoNativeRows),
                    message: .message(.nativeSwiftProfileEmptySectionMessage)
                )
            } else {
                typedCollectionRows
            }
        }
    }

    @ViewBuilder
    private var typedCollectionRows: some View {
        switch viewModel.userProfile.collection {
        case .none:
            EmptyView()
        case let .posts(posts):
            ForEach(Array(posts.enumerated()), id: \.element.id) { position, row in
                if row.post.contentPresentation(
                    viewerId: currentUserId, isStaffViewer: isStaffViewer
                ) == .removedForAuthor {
                    VStack(alignment: .leading, spacing: Spacing.xs) {
                        PostCard(
                            post: row.post,
                            authorName: AccountNamePresentation.cardAuthor(of: row.post),
                            imageConfig: profileImageConfig,
                            hideDownCount: hideDownCount,
                            currentUserId: currentUserId,
                            isStaffViewer: isStaffViewer,
                            onViewAppeals: { onNavigate("/my/appeals") }
                        )
                        Button { onNavigate(NativeUserProfileNavigationTarget.post(row)) } label: {
                            Image(systemName: "arrow.up.right.square")
                        }
                        .accessibilityLabel(UiMessages.string(
                            .nativeSwiftRouteMetadataMainPostDetailPostDetailTitle, locale: nativeUiLocale
                        ))
                    }
                    .readerItem(row.post.id, position: position)
                } else {
                    Button { onNavigate(NativeUserProfileNavigationTarget.post(row)) } label: {
                        PostCard(
                            post: row.post,
                            authorName: AccountNamePresentation.cardAuthor(of: row.post),
                            imageConfig: profileImageConfig,
                            hideDownCount: hideDownCount,
                            currentUserId: currentUserId,
                            isStaffViewer: isStaffViewer
                        )
                    }
                    .buttonStyle(.plain)
                    .accessibilityIdentifier("public-profile-post-row")
                    .readerItem(row.post.id, position: position)
                }
                ExperienceSeriesLatestLinks(
                    post: row.post, viewerId: currentUserId, isStaffViewer: isStaffViewer, onNavigate: onNavigate
                )
                HackerNewsReferencesView(references: viewModel.profileHackerNewsReferences[row.post.id])
            }
        case let .users(users):
            ForEach(users) { user in
                Button { onNavigate(NativeUserProfileNavigationTarget.user(user)) } label: {
                    UserRow(
                        user: user,
                        avatarURL: profileImageConfig.imageURL(for: user.profileImagePlacement, width: 96)
                    )
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("public-profile-user-row")
            }
        case let .topics(topics):
            ForEach(topics) { topic in
                Button { onNavigate(NativeUserProfileNavigationTarget.topic(topic)) } label: {
                    NativeUserProfileTopicRow(
                        topic: topic,
                        isStaffViewer: isStaffViewer,
                        imageConfig: profileImageConfig
                    )
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("public-profile-topic-row")
            }
        case let .sources(sources):
            ForEach(sources) { source in
                Button { onNavigate(NativeUserProfileNavigationTarget.source(source)) } label: {
                    RssFeedSourceCard(source: source, isStaffViewer: isStaffViewer)
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("public-profile-source-row")
            }
        case let .communities(communities):
            ForEach(communities) { community in
                Button { onNavigate(NativeUserProfileNavigationTarget.community(community)) } label: {
                    NativeUserProfileCommunityRow(
                        community: community, isStaffViewer: isStaffViewer, imageConfig: profileImageConfig
                    )
                }
                .buttonStyle(.plain)
                .accessibilityIdentifier("public-profile-community-row")
            }
        case let .shares(items, _):
            sharedRows(items)
        case let .referralLinks(links):
            ForEach(links) { link in
                NativeUserProfileReferralLinkRow(link: link) {
                    NativeUserProfileNavigationTarget.referralLink(link).map(onNavigate)
                }
            }
        }
    }
}

private struct NativeUserProfileTopicRow: View {
    let topic: Topic
    let isStaffViewer: Bool
    let imageConfig: AppConfig

    var body: some View {
        HStack(spacing: Spacing.sm) {
            if let logoURL = imageConfig.imageURL(for: topic.logoImagePlacement, width: 80),
               let url = URL(string: logoURL) {
                AsyncImageView(
                    urlString: url.absoluteString,
                    baseURL: imageConfig.imageBaseURL,
                    contentMode: .fill
                )
                .frame(width: 40, height: 40)
                .clipShape(RoundedRectangle(cornerRadius: 6, style: .continuous))
                .accessibilityHidden(true)
                .accessibilityIdentifier("public-profile-topic-logo")
            } else {
                Image(systemName: "tag")
                    .frame(width: 40, height: 40)
                    .accessibilityHidden(true)
            }
            VStack(alignment: .leading, spacing: Spacing.xs) {
                Text(topic.name).font(Typography.subheadline).fontWeight(.semibold)
                ProvenanceBadge(
                    provenance: topic.provenance,
                    staffProvenance: topic.staffProvenance,
                    isStaffViewer: isStaffViewer
                )
                Text(topic.topicType.replacingOccurrences(of: "_", with: " "))
                    .font(Typography.caption)
                    .foregroundStyle(Colors.secondaryLabel)
            }
            Spacer(minLength: 0)
        }
        .padding(.vertical, Spacing.xs)
    }
}

private struct NativeUserProfileCommunityRow: View {
    @Environment(\.locale)
    private var nativeUiLocale
    let community: Community
    let isStaffViewer: Bool
    let imageConfig: AppConfig

    var body: some View {
        HStack(spacing: Spacing.sm) {
            CommunityPlacementAvatar(placement: community.profileImagePlacement, imageConfig: imageConfig)
            VStack(alignment: .leading, spacing: Spacing.xs) {
                Text(community.name).font(Typography.subheadline).fontWeight(.semibold)
                ProvenanceBadge(
                    provenance: community.provenance,
                    staffProvenance: community.staffProvenance,
                    isStaffViewer: isStaffViewer
                )
                Text(UiMessages.string(community.visibility.titleKey, locale: nativeUiLocale))
                    .font(Typography.caption)
                    .foregroundStyle(Colors.secondaryLabel)
            }
            Spacer(minLength: 0)
        }
        .padding(.vertical, Spacing.xs)
    }
}
