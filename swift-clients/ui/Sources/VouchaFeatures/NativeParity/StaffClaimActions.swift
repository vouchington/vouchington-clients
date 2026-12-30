import SwiftUI
import VouchaAPI
import VouchaLocalization

enum StaffClaimDecision {
    case verify, reject, revoke

    var title: UiMessageKey {
        switch self {
        case .verify: .nativeSwiftCommonVerify
        case .reject: .nativeSwiftCommunitiesReject
        case .revoke: .nativeSwiftIntegrityRevoke
        }
    }

    func endpoint(id: String, reason: String) -> Endpoint {
        switch self {
        case .verify: .verifyTopicClaim(id: id)
        case .reject: .rejectTopicClaim(id: id, reason: reason)
        case .revoke: .revokeTopicClaim(id: id, reason: reason)
        }
    }
}

@MainActor
@Observable
final class StaffClaimForm {
    private struct Decision: Decodable { let id: String }
    private struct Response: Decodable {
        let claim: Decision
    }

    var selection: StaffClaimDecision?
    var reason = ""
    var failed = false
    private(set) var task: Task<Void, Never>?

    var canConfirm: Bool {
        selection != nil && task == nil &&
            (selection == .verify || !reason.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
    }

    func confirm(model: PendingTopicClaimsModel, client: APIClient, id: String) {
        guard canConfirm, let selection, model.verified == (selection == .revoke),
              let epoch = model.owner, epoch == client.sessionEpoch else { return }
        let endpoint = selection.endpoint(id: id, reason: reason.trimmingCharacters(in: .whitespacesAndNewlines))
        failed = false
        task = Task {
            defer { task = nil }
            guard epoch == client.sessionEpoch, model.owner == epoch,
                  model.pages.items.contains(where: { $0.id == id }) else { return }
            do {
                let response: Response = try await client.send(endpoint, expectedSessionEpoch: epoch)
                guard model.owner == epoch, client.sessionEpoch == epoch else { return }
                guard response.claim.id == id else {
                    failed = true
                    return
                }
                model.pages.remove { $0.id == id }
            } catch {
                if model.owner == epoch, client.sessionEpoch == epoch { failed = true }
            }
        }
    }
}

struct StaffClaimActions: View {
    @Environment(\.locale)
    private var locale
    let model: PendingTopicClaimsModel
    let client: APIClient
    let id: String
    @State
    var form = StaffClaimForm()

    var body: some View {
        @Bindable var draft = form
        VStack(alignment: .leading) {
            if let choice = form.selection {
                Text(UiMessages.string(choice.title, locale: locale)).bold()
                if choice != .verify {
                    TextField(UiMessages.string(.nativeSwiftIntegrityReason, locale: locale), text: $draft.reason)
                }
                if form.failed { Text(UiMessages.string(.nativeCommonSomethingWentWrong, locale: locale)) }
                HStack {
                    Button(UiMessages.string(.nativeSwiftCommonConfirm, locale: locale)) {
                        form.confirm(model: model, client: client, id: id)
                    }
                    .disabled(!form.canConfirm)
                    Button(UiMessages.string(.nativeSwiftCommonCancel, locale: locale)) {
                        form.selection = nil
                        form.failed = false
                        form.reason = ""
                    }
                }
            } else if model.verified {
                action(.revoke)
            } else {
                HStack {
                    action(.verify)
                    action(.reject)
                }
            }
        }
        .disabled(form.task != nil)
    }

    private func action(_ decision: StaffClaimDecision) -> some View {
        Button(UiMessages.string(decision.title, locale: locale)) { form.selection = decision }
    }
}
