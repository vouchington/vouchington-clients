import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

extension RSSFeedListView {
    var loadedListView: some View {
        let positions = viewModel.impressionPositions
        return List {
            if let admissionErrorMessageKey {
                Text(UiMessages.string(admissionErrorMessageKey, locale: nativeUiLocale))
                    .font(Typography.subheadline)
                    .foregroundStyle(Colors.secondaryLabel)
                    .accessibilityAddTraits(.isStaticText)
            }
            ForEach(viewModel.feedRows) { row in
                VStack(alignment: .leading, spacing: Spacing.xs) {
                    if let share = row.share {
                        FeedShareByline(
                            share: share, deliveryId: row.deliveryId, viewerId: isSignedIn ? currentUserId : nil,
                            reports: viewModel.noteReports
                        )
                    }
                    rssFeedArticleCard(row.item)
                        .readerItem(row.item.id, position: positions[row.id] ?? -1)
                    #if os(macOS)
                        .background {
                            if #unavailable(macOS 15), viewModel.inlineMode {
                                InlineFeedAnchor(scroll: scroll)
                            }
                        }
                    #endif
                    storyRelatedArticlesView(for: row, primaryPosition: positions[row.id] ?? -1)
                    if let embed = viewModel.embedsByItemId[row.item.id] {
                        ProviderEmbedPreview(embed: embed)
                            .readerLink(.article(row.item.id))
                    }
                    if isSignedIn, let currentUserId {
                        HStack {
                            Spacer()
                            FollowerDistributionActions(
                                client: viewModel.client,
                                currentUserId: currentUserId,
                                target: .rssFeedItem(row.item.id)
                            )
                        }
                    }
                    if showsPlaybackAccessory, shouldShowPlaybackAccessory(for: row.item) {
                        RSSFeedPlaybackAccessoryView(
                            item: row.item,
                            isCurrentItem: playbackController.isCurrentItem(row.item),
                            isPlaying: playbackController.isCurrentItem(row.item) && playbackController.isPlaying,
                            onPlayPauseTap: {
                                _ = Task<Void, Never> { await playbackController.togglePlayback(for: row.item) }
                            }
                        )
                        .readerLink(.article(row.item.id))
                    }
                    if row.showsStory, isSignedIn, viewModel.canStartStoryDiscussion(rssFeedItemId: row.item.id) {
                        Button {
                            _ = Task<Void, Never> {
                                if let destination = await viewModel.startStoryDiscussion(rssFeedItemId: row.item.id) {
                                    storyDiscussionDestination = destination
                                }
                            }
                        } label: {
                            if viewModel.isStartingStoryDiscussion(rssFeedItemId: row.item.id) {
                                ProgressView()
                            } else {
                                Label(
                                    UiMessages
                                        .string(.nativeSwiftRssFeedListDiscussTheFullStory, locale: nativeUiLocale),
                                    systemImage: "text.bubble"
                                )
                            }
                        }
                        .buttonStyle(.bordered)
                        .disabled(viewModel.isStartingStoryDiscussion(rssFeedItemId: row.item.id))
                    }
                    if row.showsStory,
                       let destination = viewModel.storyDiscussionDestination(rssFeedItemId: row.item.id) {
                        openStoryDiscussionButton(destination)
                    }
                }
            }
            HybridPaginationControl(
                hasMore: viewModel.hasMore,
                isLoading: viewModel.isLoading,
                hasError: viewModel.hasPaginationError,
                automaticLoadingPaused: viewModel.pagination.needsManualContinuation
            ) {
                await viewModel.loadNextPage()
            }
            .listRowSeparator(.hidden)
            if viewModel.inlineMode, !viewModel.hasMore, viewModel.contentType == .news {
                // Let the final article end cross the same boundary as every other article.
                Color.clear
                    .containerRelativeFrame(.vertical)
                    .accessibilityHidden(true)
                    .listRowSeparator(.hidden)
            }
        }
        .readerViewport()
        .listStyle(.plain)
    }
}

private extension RSSFeedListView {
    func shouldShowPlaybackAccessory(for item: RssFeedItem) -> Bool {
        guard case .embedOnlyVideo = item.playbackKind else {
            return true
        }
        return viewModel.embedsByItemId[item.id]?.approvedPlayback == nil
    }

    var admissionErrorMessageKey: UiMessageKey? {
        guard case let .error(.api(_, code)) = viewModel.state else { return nil }
        return NativeContributionAdmissionPresentation.messageKey(code)
    }

    var showsPlaybackAccessory: Bool {
        viewModel.contentType != .news
    }
}

#if os(macOS)
    /// Only a mounted row knows which native scroll view owns this list.
    struct InlineFeedAnchor: NSViewRepresentable {
        let scroll: InlineScrollIntent

        func makeNSView(context _: Context) -> Anchor {
            Anchor()
        }

        func updateNSView(_ view: Anchor, context _: Context) {
            view.scroll = scroll
            view.connect()
        }

        final class Anchor: NSView {
            weak var scroll: InlineScrollIntent?

            override func viewDidMoveToWindow() {
                super.viewDidMoveToWindow()
                connect()
            }

            func connect() {
                if let feed = enclosingScrollView, window != nil { scroll?.feed = feed }
            }
        }
    }
#endif
