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
                .disabled(viewModel.isLoading || viewModel.federationSave != nil || (!enabled && username == nil))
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

/// A refresh can begin while the PATCH is pending and receive its older snapshot
/// after the PATCH completes. Only that overlapping read carries this result.
@MainActor
final class FederationSave {
    let owner: String
    let epoch: UInt64
    var saved: Bool?

    init(owner: String, epoch: UInt64) {
        self.owner = owner
        self.epoch = epoch
    }
}

extension SettingsViewModel {
    func saveFederation(_ enabled: Bool, owner: String, epoch: UInt64, allowOptIn: Bool) async {
        guard let client, epoch == client.sessionEpoch, !isLoading, federationSave == nil,
              let identity, identity.id == owner, (identity.fediverseFederationEnabled == true) != enabled,
              !enabled || (allowOptIn && identity.username?.ifNotEmpty != nil) else { return }
        let change = FederationSave(owner: owner, epoch: epoch)
        federationSave = change
        let generation = settingsLoadGeneration
        state = .loading
        statusMessage = nil
        let updated: SettingsUserResponse? = try? await client.send(
            .setFederation(userID: owner, enabled: enabled), expectedSessionEpoch: epoch
        )
        guard federationSave === change else { return }
        federationSave = nil
        if generation == settingsLoadGeneration { state = .loaded }
        if let user = updated?.user, user.id == owner, user.fediverseFederationEnabled == enabled {
            change.saved = enabled
        }
        reconcileFederation(change)
    }

    func reconcileFederation(_ change: FederationSave) {
        guard let identity else { return }
        guard identity.id == change.owner, client?.sessionEpoch == change.epoch else {
            if federationSave === change { federationSave = nil }
            return
        }
        guard federationSave !== change else { return }
        guard let enabled = change.saved else {
            statusMessage = .message(.extractedMyFediverseFollowingSaveFailed)
            return
        }
        self.identity = identity.withFederationEnabled(enabled)
        statusMessage =
            .message(enabled ? .extractedMyFediverseFollowingTurnedOn : .extractedMyFediverseFollowingTurnedOff)
    }
}
