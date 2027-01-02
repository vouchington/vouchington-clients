import SwiftUI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization

extension NativeCommentThreadSurface {
    var body: some View {
        @Bindable
        var viewModel = viewModel

        return ScrollView {
            VStack(alignment: .leading, spacing: Spacing.lg) {
                let deletedRoot = viewModel.didDeleteRoot && viewModel.rootPost == nil
                if let refusal = viewModel.deletionRefusal {
                    Label(UiMessages.string(refusal, locale: nativeUiLocale), systemImage: "exclamationmark.triangle")
                        .foregroundStyle(Colors.negativeVote)
                }
                if let message = viewModel.deletionMessage {
                    Text(UiMessages.string(message, locale: nativeUiLocale))
                }
                if viewModel.communityReviewState == nil, !deletedRoot {
                    sortPicker
                }

                if let rootPost = viewModel.rootPost {
                    let readOnly = viewModel.communityReviewState?.isReadOnly == true
                    if let state = viewModel.communityReviewState {
                        NativeCommunityReviewNotice(state: state, reason: viewModel.communityRejectionReason)
                    }
                    CommentThreadPostSection(
                        title: rootPost.title.map(UiVerbatimText.verbatim)
                            ?? rootPost.slug.map(UiVerbatimText.verbatim)
                            ?? .message(.nativeSwiftPresentationValuesCommentThread),
                        post: rootPost,
                        imageConfig: imageConfig,
                        embed: viewModel.postEmbedsByPostId[rootPost.id],
                        pathText: "/\(threadRootType(rootPost))/\(viewModel.rootPostId)",
                        voteChoice: viewModel.voteChoicesByPostId[rootPost.id],
                        isSignedIn: isSignedIn,
                        canCreateVote: canCreateVote && !viewModel.inFlightVotePostIds.contains(rootPost.id),
                        showSignIn: showSignIn,
                        hideDownCount: hideDownCount,
                        isRoot: true,
                        isCollapsed: false,
                        onToggleCollapse: {},
                        onVote: { handleVote(postId: rootPost.id, choice: $0) },
                        onReply: { startReply(post: rootPost, quote: false) },
                        onQuote: { startReply(post: rootPost, quote: true) },
                        onSave: { handleSave(postId: rootPost.id) },
                        onReport: !readOnly && canReport(post: rootPost) ? { startReport(post: rootPost) } : nil,
                        onEdit: !readOnly && rootPost.canEditContent == true ? { startEdit(post: rootPost) } : nil,
                        onDelete: !readOnly && rootPost.canDelete == true ? { startDelete(post: rootPost) } : nil,
                        onLock: !readOnly && rootPost.canLock == true ? { handleLock(post: rootPost) } : nil,
                        isSaved: viewModel.bookmarksByPostId[rootPost.id]?["save"] ?? false,
                        currentUserId: currentUserId,
                        isStaffViewer: isStaffViewer,
                        onViewAppeals: { onNavigate("/my/appeals") },
                        isUnpublished: viewModel.communityReviewState != nil,
                        manuallyUnread: viewModel.readBookmark.manuallyUnread
                    )
                    if let client {
                        BlueskyPostShare(
                            post: rootPost, baseURL: client.baseURL, enabled: fediverseEnabled,
                            isSignedIn: isSignedIn, underReview: viewModel.communityReviewState != nil
                        )
                    }
                    if isSignedIn, currentUserId == viewModel.currentUserId {
                        OpenedPostBookmark(viewer: postReadViewer, thread: viewModel)
                    }
                    if isSignedIn, currentUserId == viewModel.currentUserId, let postId = viewModel.authorProofPostId {
                        AuthorProofPanel(model: AuthorProofModel(thread: viewModel, postId: postId))
                            .id([postId, currentUserId])
                    }
                    if isSignedIn, currentUserId == viewModel.currentUserId,
                       let target = StaffProofTarget(
                           thread: viewModel,
                           admin: isAdministrator,
                           viewer: postReadViewer
                       ) {
                        StaffProofPanel(model: StaffProofModel(thread: viewModel, target: target))
                            .id(target)
                    }
                    HackerNewsReferencesView(
                        references: viewModel.hackerNewsReferencesByPostId[rootPost.id],
                        expanded: true
                    )
                    .readerLink(.references(.post, rootPost.id))
                    if !readOnly {
                        ExperienceSeriesPanel(
                            post: rootPost, client: client, currentUserId: currentUserId, onNavigate: onNavigate
                        )
                    }
                    if !readOnly, let programId = rootPost.experienceReferralProgramId, let client {
                        ExperienceReferralLinks(client: client, programId: programId)
                            .id([rootPost.id, programId, currentUserId])
                    }
                    ReviewLinkedExperiencesView(
                        experiences: viewModel.reviewLinkedExperiences, onNavigate: onNavigate
                    )
                    NativePostAuthorBio(aside: viewModel.authorAside)
                    if let client, viewModel.communityReviewState == nil, canDistribute(rootPost) {
                        HStack {
                            Spacer()
                            FollowerDistributionActions(
                                client: client,
                                currentUserId: currentUserId,
                                target: .post(rootPost.id)
                            )
                        }
                    }

                    if let client, isSignedIn, !readOnly {
                        ReviewRatingEditor(client: client, post: rootPost, viewer: currentUserId)
                            .id(client.sessionEpoch)
                            .id(rootPost.id)
                    }

                    ancestorPaginationControl

                    if !viewModel.ancestorPosts.isEmpty {
                        VStack(alignment: .leading, spacing: Spacing.md) {
                            Text(UiMessages.string(.nativeSwiftCommentThreadAncestorChain, locale: nativeUiLocale))
                                .font(Typography.headline)
                            ForEach(viewModel.ancestorPosts, id: \.id) { post in
                                CommentThreadPostSection(
                                    title: authorName(for: post),
                                    post: post,
                                    imageConfig: imageConfig,
                                    embed: viewModel.postEmbedsByPostId[post.id],
                                    pathText: "/\(threadRootType(rootPost))/\(viewModel.rootPostId)/comment/\(post.id)",
                                    voteChoice: viewModel.voteChoicesByPostId[post.id],
                                    isSignedIn: isSignedIn,
                                    canCreateVote: canCreateVote && !viewModel.inFlightVotePostIds.contains(post.id),
                                    showSignIn: showSignIn,
                                    hideDownCount: hideDownCount,
                                    isRoot: false,
                                    isCollapsed: false,
                                    onToggleCollapse: {},
                                    onVote: { handleVote(postId: post.id, choice: $0) },
                                    onReply: { startReply(post: post, quote: false) },
                                    onQuote: { startReply(post: post, quote: true) },
                                    onSave: { handleSave(postId: post.id) },
                                    onReport: canReport(post: post) ? { startReport(post: post) } : nil,
                                    onEdit: post.canEditContent == true ? { startEdit(post: post) } : nil,
                                    onDelete: post.canDelete == true ? { startDelete(post: post) } : nil,
                                    onLock: post.canLock == true ? { handleLock(post: post) } : nil,
                                    isSaved: viewModel.bookmarksByPostId[post.id]?["save"] ?? false,
                                    currentUserId: currentUserId,
                                    isStaffViewer: isStaffViewer,
                                    onViewAppeals: { onNavigate("/my/appeals") },
                                    reveals: viewModel.commentReveals
                                )
                            }
                        }
                    }

                    if viewModel.communityReviewState == nil {
                        commentsSection(rootPost: rootPost)
                    }
                } else if viewModel.isLoading {
                    ProgressView()
                        .frame(maxWidth: .infinity, alignment: .center)
                } else if !deletedRoot, let message = loadErrorMessage {
                    EmptyStateView(
                        icon: "exclamationmark.triangle",
                        title: .message(.nativeSwiftEmptyStateUnableToLoadThread),
                        message: .verbatim(message)
                    )
                }
            }
            .padding(Spacing.md)
        }
        .sheet(item: $composer, content: composerSheet)
        .emailVerificationRecovery(
            client: client,
            gate: viewModel.emailVerificationGate
        )
        .readerActivity(client: isSignedIn ? client : nil)
        .onDisappear { viewModel.endThreadActivation() }
        .task(id: loadTaskId) {
            guard !Task.isCancelled else { return }
            viewModel.beginThreadActivation()
            await loadThread()
        }
        .onChange(of: currentUserId) { _, newValue in
            replaceCommentThreadModel(userId: newValue, signedIn: isSignedIn)
        }
        .onChange(of: isSignedIn) { _, signedIn in
            replaceCommentThreadModel(userId: signedIn ? currentUserId : nil, signedIn: signedIn)
        }
        .onChange(of: isStaffViewer) { _, _ in
            replaceCommentThreadModel(userId: currentUserId, signedIn: isSignedIn)
        }
    }
}
