import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

public struct FollowerDistributionActions: View {
    @Environment(\.locale)
    private var nativeUiLocale
    @Environment(\.profileShareAudience)
    private var profile
    @State
    private var isNotePresented = false
    @State
    private var isSendSheetPresented = false
    @State
    private var isShareFailurePresented = false
    @State
    private var viewModel: FollowerDistributionViewModel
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
            } else if let profile, profile.userId == currentUserId {
                Section {
                    Button {
                        Task {
                            let didShare = await viewModel.share()
                            if !didShare, viewModel.error != nil {
                                isShareFailurePresented = true
                            }
                        }
                    } label: {
                        Label(message(.shareWithFollowers), systemImage: "person.2")
                    }
                    .disabled(viewModel.isSharing)

                    Button(UiMessages.string(.sharedShareWithNote, locale: nativeUiLocale)) {
                        isNotePresented = true
                    }
                    .disabled(viewModel.isSharing)
                } header: {
                    ProfileShareDisclosure(profile: profile)
                }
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
        .alert(message(.actions), isPresented: $isShareFailurePresented) {
            Button(UiMessages.string(.nativeSwiftCommonOK, locale: nativeUiLocale), role: .cancel) {
                viewModel.clearError()
            }
        } message: {
            Text(message(.unableToShare))
        }
        .sheet(isPresented: $isSendSheetPresented, onDismiss: viewModel.resetSendSheet) {
            Self.sendSheet(viewModel: viewModel, client: client)
        }
        .sheet(isPresented: $isNotePresented, onDismiss: viewModel.resetSendSheet) {
            if let profile, profile.userId == currentUserId {
                ShareNoteSheet(viewModel: viewModel, profile: profile)
            }
        }
        .onChange(of: currentUserId) { _, nextUserId in
            isNotePresented = false
            isSendSheetPresented = false
            isShareFailurePresented = false
            viewModel.replaceContext(currentUserId: nextUserId, target: target)
        }
        .onChange(of: target) { _, nextTarget in
            isNotePresented = false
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
