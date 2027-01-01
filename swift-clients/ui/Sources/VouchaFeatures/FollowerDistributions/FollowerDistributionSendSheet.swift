import SwiftUI
import VouchaCore
import VouchaLocalization
import VouchaModels

struct FollowerDistributionSendSheet: View {
    @Environment(\.dismiss)
    private var dismiss
    @Environment(\.locale)
    var nativeUiLocale
    @Bindable
    var viewModel: FollowerDistributionViewModel
    let imageConfig: AppConfig

    init(viewModel: FollowerDistributionViewModel, imageConfig: AppConfig = .shared) {
        self.viewModel = viewModel
        self.imageConfig = imageConfig
    }

    var body: some View {
        NavigationStack {
            Form {
                Picker(message(.audience), selection: $viewModel.sendsToAllFollowers) {
                    Text(message(.allFollowers)).tag(true)
                    Text(message(.selectedFollowers)).tag(false)
                }
                .pickerStyle(.segmented)

                DistributionNoteField(viewModel: viewModel)
                if !viewModel.sendsToAllFollowers {
                    TextField(
                        message(.searchFollowers),
                        text: Binding(
                            get: { viewModel.query },
                            set: { query in Task { await viewModel.searchRecipients(query: query) } }
                        )
                    )
                    ForEach(displayedRecipients) { recipient in
                        recipientToggle(recipient)
                            .disabled(!viewModel.canToggleRecipient(recipient.id))
                    }
                    if viewModel.canLoadMoreRecipients {
                        Button(message(.loadMoreFollowers)) { Task { await viewModel.loadMoreRecipients() } }
                    }
                }
            }
            .disabled(viewModel.isSending)
            .navigationTitle(message(.sendToFollowers))
            .task { await viewModel.loadRecipientLimit() }
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button(UiMessages.string(.commonCancel, locale: nativeUiLocale)) { dismiss() }
                        .disabled(viewModel.isSending)
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button(UiMessages.string(.nativeSwiftCommonSend, locale: nativeUiLocale)) {
                        Task {
                            if await viewModel.send() {
                                dismiss()
                            }
                        }
                    }
                    .disabled(!viewModel.canSend || viewModel.isSending)
                }
            }
        }
        .interactiveDismissDisabled(viewModel.isSending)
        .alert(message(.actions), isPresented: errorIsPresented) {
            Button(UiMessages.string(.nativeSwiftCommonOK, locale: nativeUiLocale), role: .cancel) {
                viewModel.clearError()
            }
        } message: {
            Text(message(.unableToSend))
        }
    }

    private var errorIsPresented: Binding<Bool> {
        Binding(get: { viewModel.error != nil }, set: {
            if !$0 {
                viewModel.clearError()
            }
        })
    }

    var displayedRecipients: [PublicUser] {
        let selected = viewModel.selectedRecipients
        let selectedIds = Set(selected.map(\.id))
        return selected + viewModel.recipients.filter { !selectedIds.contains($0.id) }
    }

    private func message(_ key: FollowerDistributionCopy) -> String {
        UiMessages.string(key.messageKey, locale: nativeUiLocale)
    }

}

enum FollowerDistributionCopy {
    case actions, shareWithFollowers, sendToFollowers, audience, allFollowers
    case selectedFollowers, searchFollowers, loadMoreFollowers, unableToSend, unableToShare

    var messageKey: UiMessageKey {
        switch self {
        case .actions: .nativeSwiftFollowerDistributionActions
        case .shareWithFollowers: .nativeSwiftFollowerDistributionShareWithFollowers
        case .sendToFollowers: .nativeSwiftFollowerDistributionSendToFollowers
        case .audience: .nativeSwiftFollowerDistributionAudience
        case .allFollowers: .nativeSwiftFollowerDistributionAllFollowers
        case .selectedFollowers: .nativeSwiftFollowerDistributionSelectedFollowers
        case .searchFollowers: .nativeSwiftFollowerDistributionSearchFollowers
        case .loadMoreFollowers: .nativeSwiftFollowerDistributionLoadMoreFollowers
        case .unableToSend: .nativeSwiftFollowerDistributionUnableToSend
        case .unableToShare: .nativeSwiftFollowerDistributionUnableToShare
        }
    }
}
