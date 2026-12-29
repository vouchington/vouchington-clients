import SwiftUI
import VouchaAPI
import VouchaLocalization
import VouchaModels

extension SettingsSurface {
    @ViewBuilder
    var federationSection: some View {
        if let identity = viewModel.identity, let client = viewModel.client,
           fediverseEnabled || identity.fediverseFederationEnabled == true {
            let enabled = identity.fediverseFederationEnabled == true
            let username = identity.username?.ifNotEmpty
            let epoch = client.sessionEpoch
            section(.extractedMyFediverseFollowingTitle, systemImage: "network") {
                Toggle(UiMessages.string(.extractedMyFediverseFollowingLabel, locale: nativeUiLocale), isOn: Binding(
                    get: { enabled },
                    set: { value in
                        Task {
                            await viewModel.saveFederation(
                                value, owner: identity.id, epoch: epoch, allowOptIn: fediverseEnabled
                            )
                        }
                    }
                ))
                .disabled(viewModel.isLoading || (!enabled && username == nil))
                Text(UiMessages.string(.extractedMyFediverseFollowingDescription, locale: nativeUiLocale))
                if let username, let host = client.baseURL.host {
                    LabeledContent(UiMessages.string(.extractedMyFediverseFollowingAddress, locale: nativeUiLocale)) {
                        Text(verbatim: UiMessages.string(.userContent("@\(username)@\(host)"), locale: nativeUiLocale))
                            .textSelection(.enabled)
                    }
                } else if username == nil {
                    Text(UiMessages.string(.extractedMyFediverseFollowingUsernameRequired, locale: nativeUiLocale))
                }
            }
        }
    }
}

extension SettingsViewModel {
    func saveFederation(_ enabled: Bool, owner: String, epoch: UInt64, allowOptIn: Bool) async {
        guard let client, epoch == client.sessionEpoch, !isLoading,
              let identity, identity.id == owner, (identity.fediverseFederationEnabled == true) != enabled,
              !enabled || (allowOptIn && identity.username?.ifNotEmpty != nil) else { return }
        let generation = settingsLoadGeneration
        state = .loading
        statusMessage = nil
        let updated: SettingsUserResponse? = try? await client.send(
            .setFederation(userID: owner, enabled: enabled), expectedSessionEpoch: epoch
        )
        guard generation == settingsLoadGeneration, self.identity?.id == owner else { return }
        state = .loaded
        guard epoch == client.sessionEpoch else { return }
        guard let user = updated?.user, user.id == owner, user.fediverseFederationEnabled == enabled else {
            statusMessage = .message(.extractedMyFediverseFollowingSaveFailed)
            return
        }
        self.identity = user
        statusMessage =
            .message(enabled ? .extractedMyFediverseFollowingTurnedOn : .extractedMyFediverseFollowingTurnedOff)
    }
}
