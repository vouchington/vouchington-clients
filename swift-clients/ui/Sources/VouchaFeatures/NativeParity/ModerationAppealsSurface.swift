import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct ModerationAppealsSurface: View {
    @Environment(\.locale)
    private var nativeUiLocale
    @State
    var viewModel: ModerationAppealsViewModel

    init(
        client: APIClient?,
        isSignedIn: Bool,
        isAdministrator: Bool,
        isSiteModerator: Bool,
        currentUserId: String? = nil,
        admissionStore: AppealAIRerunAdmissionStore? = nil
    ) {
        _viewModel = State(initialValue: ModerationAppealsViewModel(
            client: client,
            isSignedIn: isSignedIn,
            isAdministrator: isAdministrator,
            isSiteModerator: isSiteModerator,
            currentUserId: currentUserId,
            admissionStore: admissionStore
        ))
    }

    init(viewModel: ModerationAppealsViewModel) {
        _viewModel = State(initialValue: viewModel)
    }

    @State
    private var selectedSummary: ModerationAppealSummary?

    var body: some View {
        if !viewModel.isSignedIn {
            EmptyStateView(
                icon: "person.crop.circle.badge.exclamationmark",
                title: .message(.nativeSwiftEmptyStateSignInRequired),
                message: .message(.nativeSwiftModerationAppealsSignInMessage)
            )
        } else if !viewModel.canAccess {
            EmptyStateView(
                icon: "lock.shield",
                title: .message(.nativeSwiftModerationAppealsStaffAccessRequired),
                message: .message(.nativeSwiftModerationAppealsStaffAccessMessage)
            )
        } else {
            staffContent
                .task { await viewModel.load() }
                .onDisappear { viewModel.cancelAIReruns() }
        }
    }

    private var staffContent: some View {
        VStack(alignment: .leading, spacing: Spacing.md) {
            if let client = viewModel.client {
                StaffClassifierButton(client: client)
                if viewModel.isAdministrator { CalibrationButton(client: client) }
            }
            Picker(
                UiMessages.string(.nativeSwiftModerationAppealsStatus, locale: nativeUiLocale),
                selection: statusBinding
            ) {
                ForEach([ModerationAppealStatus.pending, .resolved, .dismissed], id: \.self) { status in
                    Text(UiMessages.string(status.titleKey, locale: nativeUiLocale)).tag(status)
                }
            }
            .pickerStyle(.segmented)

            if let errorMessage = viewModel.errorMessage {
                Text(UiMessages.string(errorMessage, locale: nativeUiLocale))
                    .foregroundStyle(.red)
                    .accessibilityIdentifier("appeals-error")
            }

            if viewModel.isLoading, viewModel.summaryPagination.items.isEmpty {
                ProgressView(UiMessages.string(.nativeSwiftModerationAppealsLoading, locale: nativeUiLocale))
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else if viewModel.summaryPagination.items.isEmpty {
                EmptyStateView(
                    icon: "arrow.uturn.left.circle",
                    title: .message(viewModel.selectedStatus.emptyTitleKey),
                    message: .message(.nativeSwiftModerationAppealsEmptyMessage)
                )
            } else {
                appealsList
            }
        }
        .padding(Spacing.md)
    }

    private var appealsList: some View {
        ScrollView {
            LazyVStack(alignment: .leading, spacing: Spacing.md) {
                ForEach(viewModel.summaryPagination.items) { appeal in
                    Button { selectedSummary = appeal } label: {
                        StaffModerationSummaryRow(appeal: appeal)
                    }
                    .buttonStyle(.plain)
                }
                if let error = viewModel.loadMoreErrorMessage {
                    Text(UiMessages.string(error, locale: nativeUiLocale)).foregroundStyle(.red)
                }
                HybridPaginationControl(
                    hasMore: viewModel.summaryPagination.hasMore,
                    isLoading: viewModel.summaryPagination.isLoading,
                    hasError: viewModel.summaryPagination.lastError != nil
                ) {
                    await viewModel.loadMore()
                }
            }
        }
        .sheet(item: $selectedSummary, content: { summary in
            ModerationAppealDetail(viewModel: viewModel, id: summary.id)
        })
    }

    private var statusBinding: Binding<ModerationAppealStatus> {
        Binding(
            get: { viewModel.selectedStatus },
            set: { status in Task { await viewModel.selectStatus(status) } }
        )
    }
}

extension ModerationAppealStatus {
    var emptyTitleKey: UiMessageKey {
        switch self {
        case .pending: .nativeSwiftModerationAppealsNoPendingAppeals
        case .resolved: .nativeSwiftModerationAppealsNoResolvedAppeals
        case .dismissed: .nativeSwiftModerationAppealsNoDismissedAppeals
        }
    }
}
