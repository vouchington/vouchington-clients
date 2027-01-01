import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

public struct NotificationsListView: View {
    @Environment(\.locale)
    var nativeUiLocale
    public let viewModel: NotificationsListViewModel
    public let onNavigateToTargetPath: (String) -> Void
    @State
    private var isNavigating = false
    var inspectionDidAppear: ((Self) -> Void)?

    public init(
        viewModel: NotificationsListViewModel,
        onNavigateToTargetPath: @escaping (String) -> Void = { _ in }
    ) {
        self.viewModel = viewModel
        self.onNavigateToTargetPath = onNavigateToTargetPath
    }

    public var body: some View {
        @Bindable var model = viewModel
        Group {
            if viewModel.items.isEmpty {
                emptyOrLoadingView
            } else {
                loadedListView
            }
        }
        .navigationTitle(UiMessages.string(.nativeSwiftNotificationsListNotifications, locale: nativeUiLocale))
        .onAppear { inspectionDidAppear?(self) }
        .task { await viewModel.load() }
        .task { await viewModel.unread.poll(client: viewModel.client) }
        .safeAreaInset(edge: .top) {
            if let count = viewModel.unread.count {
                Label {
                    Text(verbatim: UiMessages.cappedNumber(
                        Double(count.value), capped: count.capped, locale: nativeUiLocale
                    ))
                } icon: {
                    Image(systemName: "bell.badge")
                }
            }
        }
        .refreshable { await viewModel.reload() }
        .sheet(item: $model.decision) { target in
            ClaimDecisionView(target: target, client: viewModel.client)
        }
        .toolbar {
            ToolbarItem(placement: .primaryAction) {
                Button(UiMessages.string(.nativeSwiftNotificationsListMarkAllRead, locale: nativeUiLocale)) {
                    Task { await viewModel.markAllRead() }
                }
                .disabled(viewModel.items.isEmpty)
            }
            ToolbarItem(placement: .primaryAction) {
                Button(UiMessages.string(.nativeSwiftNotificationsListSettings, locale: nativeUiLocale)) {
                    onNavigateToTargetPath("/my/notification-settings")
                }
            }
        }
    }

    @ViewBuilder
    private var emptyOrLoadingView: some View {
        switch viewModel.state {
        case .loading:
            LoadingView()
        case let .error(error):
            ErrorStateView(error: error) {
                await viewModel.reload()
            }
        default:
            EmptyStateView(
                icon: "bell",
                title: .message(.nativeSwiftEmptyStateNoNotifications),
                message: .message(.nativeSwiftEmptyStateNoNotificationsMessage)
            )
        }
    }

    private var loadedListView: some View {
        List {
            ForEach(viewModel.items) { notification in
                let isRead = viewModel.isRead(notification)
                let content = viewModel.content(for: notification)
                NotificationCard(
                    notification: notification,
                    title: content.title,
                    detail: content.excerpt,
                    senderNote: content.senderNote,
                    isRead: isRead
                )
                .opacity(isRead ? 0.6 : 1.0)
                .contentShape(Rectangle())
                .onTapGesture {
                    guard !isNavigating else { return }
                    isNavigating = true
                    Task {
                        defer { isNavigating = false }
                        if let targetPath = await viewModel.activate(notification: notification) {
                            if let target = ClaimDecision(notification, path: targetPath) {
                                viewModel.decision = target
                            } else {
                                onNavigateToTargetPath(targetPath)
                            }
                        }
                    }
                }
                if let sender = notification.sentById, let text = content.senderNote {
                    DeliveryNoteReportButton(
                        note: .init(
                            deliveryId: notification.id, senderId: sender,
                            text: UiMessages.string(text, locale: nativeUiLocale)
                        ),
                        reports: viewModel.noteReports
                    )
                }
            }
            HybridPaginationControl(
                hasMore: viewModel.hasMore,
                isLoading: viewModel.isLoading,
                hasError: viewModel.hasPaginationError
            ) {
                await viewModel.loadNextPage()
            }
            .listRowSeparator(.hidden)
        }
        .listStyle(.plain)
    }
}
