import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization

public struct FollowerDistributionActions: View {
    @Environment(\.locale)
    private var nativeUiLocale
    @Environment(\.profileShareAudience)
    private var profile
    @Environment(\.retainedAccountEpoch)
    private var retainedAccountEpoch
    @State
    private var shareMode: ShareMode?
    @State
    private var isSendSheetPresented = false
    @State
    private var isShareFailurePresented = false
    @State
    private(set) var viewModel: FollowerDistributionViewModel
    private let client: APIClient
    private let currentUserId: String?
    private let target: FollowerDistributionTarget

    public init(client: APIClient, currentUserId: String?, target: FollowerDistributionTarget) {
        self.client = client
        self.currentUserId = currentUserId
        self.target = target
        _viewModel = State(initialValue: .init(client: client, currentUserId: currentUserId, target: target))
    }

    public var body: some View {
        Menu {
            if viewModel.shareId != nil {
                Button(UiMessages.string(.sharedDeleteShare, locale: nativeUiLocale), role: .destructive) {
                    Task {
                        if await !(viewModel.withdraw()), viewModel.error != nil { isShareFailurePresented = true }
                    }
                }
                .disabled(viewModel.isSharing)
            } else if profile?.userId == currentUserId, currentUserId != nil {
                Button {
                    shareMode = .plain
                } label: {
                    Label(message(.shareWithFollowers), systemImage: "person.2")
                }
                .disabled(viewModel.isSharing)

                Button(UiMessages.string(.sharedShareWithNote, locale: nativeUiLocale)) {
                    shareMode = .note
                }
                .disabled(viewModel.isSharing)
            }

            Button {
                isSendSheetPresented = true
            } label: {
                Label(message(.sendToFollowers), systemImage: "paperplane")
            }
        } label: {
            Image(systemName: "square.and.arrow.up")
        }
        .accessibilityLabel(message(.actions))
        .alert(
            UiMessages.string(.sharedDeleteShare, locale: nativeUiLocale),
            isPresented: $isShareFailurePresented
        ) {
            Button(UiMessages.string(.nativeSwiftCommonOK, locale: nativeUiLocale), role: .cancel) {
                viewModel.clearError()
            }
        } message: {
            Text(verbatim: UiMessages.string(
                viewModel.failureMessage(fallback: .nativeSwiftModerationReportsActionFailed), locale: nativeUiLocale
            ))
        }
        .sheet(isPresented: $isSendSheetPresented, onDismiss: viewModel.resetSendSheet) {
            Self.sendSheet(viewModel: viewModel, client: client)
        }
        .sheet(item: $shareMode, onDismiss: viewModel.resetSendSheet) { mode in
            ShareNoteSheet(viewModel: viewModel, withNote: mode == .note)
        }
        .onChange(of: retainedAccountEpoch, initial: true) { _, epoch in
            guard viewModel.resumeAfterFailedSignOut(epoch) else { return }
            shareMode = nil
            isSendSheetPresented = false
            isShareFailurePresented = false
        }
        .onChange(of: currentUserId) { _, nextUserId in
            shareMode = nil
            isSendSheetPresented = false
            isShareFailurePresented = false
            viewModel.replaceContext(currentUserId: nextUserId, target: target)
        }
        .onChange(of: target) { _, nextTarget in
            shareMode = nil
            isSendSheetPresented = false
            isShareFailurePresented = false
            viewModel.replaceContext(currentUserId: currentUserId, target: nextTarget)
        }
    }

    private func message(_ key: FollowerDistributionCopy) -> String {
        UiMessages.string(key.messageKey, locale: nativeUiLocale)
    }

    static func sendSheet(
        viewModel: FollowerDistributionViewModel,
        client: APIClient
    ) -> FollowerDistributionSendSheet {
        FollowerDistributionSendSheet(
            viewModel: viewModel,
            imageConfig: AppConfig(baseURL: client.baseURL, imageBaseURL: client.imageBaseURL)
        )
    }
}

private enum ShareMode: String, Identifiable {
    case plain, note
    var id: String {
        rawValue
    }
}
