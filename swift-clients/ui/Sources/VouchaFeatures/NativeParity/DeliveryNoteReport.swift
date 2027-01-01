import Observation
import SwiftUI
import VouchaAPI
import VouchaAuth
import VouchaCore
import VouchaLocalization

struct DeliveryNote: Hashable {
    let deliveryId: String
    let senderId: String
    let text: String
}

@MainActor
@Observable
final class DeliveryNoteReports {
    private let client: APIClient
    private let epoch: UInt64
    private var pending: Set<String> = []
    private var submitted: Set<String> = []

    init(client: APIClient) {
        self.client = client
        epoch = client.sessionEpoch
    }

    func isPending(_ note: DeliveryNote) -> Bool {
        pending.contains(note.deliveryId)
    }

    func isReported(_ note: DeliveryNote) -> Bool {
        submitted.contains(note.deliveryId)
    }

    var isCurrent: Bool {
        epoch == client.sessionEpoch
    }

    var baseURL: URL {
        client.baseURL
    }

    func submit(_ note: DeliveryNote, reason: String, comment: String, token: String) async -> Bool {
        guard isCurrent, !note.deliveryId.isEmpty, !note.senderId.isEmpty, !token.isEmpty,
              !isReported(note), pending.insert(note.deliveryId).inserted else { return false }
        defer { pending.remove(note.deliveryId) }
        do {
            let _: EmptyResponse = try await client.send(
                .report(
                    entityType: "user", entityId: note.senderId, reason: reason,
                    note: comment.trimmedOrNil, deliveryId: note.deliveryId, turnstileToken: token
                ),
                expectedSessionEpoch: epoch
            )
            guard isCurrent else { return false }
            submitted.insert(note.deliveryId)
            return true
        } catch {
            return false
        }
    }
}

struct DeliveryNoteReportButton: View {
    @Environment(\.locale)
    private var locale
    let note: DeliveryNote
    let reports: DeliveryNoteReports
    @State private var showing = false

    var body: some View {
        if reports.isCurrent, !note.deliveryId.isEmpty, !note.senderId.isEmpty {
            let reported = reports.isReported(note)
            Button(UiMessages.string(
                reported ? .nativeSwiftModerationReportsReported : .nativeSwiftModerationReportsReport,
                locale: locale
            )) {
                showing = true
            }
            .buttonStyle(.borderless)
            .disabled(reported || reports.isPending(note))
            .sheet(isPresented: $showing) {
                DeliveryNoteReportSheet(note: note, reports: reports)
                    .id(note)
            }
        }
    }
}

struct DeliveryNoteReportSheet: View {
    @Environment(\.locale)
    private var locale
    @Environment(\.dismiss)
    private var dismiss
    let note: DeliveryNote
    let reports: DeliveryNoteReports
    @State private var reason = "spam"
    @State private var comment = ""
    @State private var verifying = false
    @State private var failed = false

    static func commentEditor(_ draft: Binding<String>) -> some View {
        TextEditor(text: Binding(
            get: { draft.wrappedValue },
            set: { draft.wrappedValue = $0.prefixByUTF16Length(1_000) }
        ))
        .frame(minHeight: 100)
    }

    var body: some View {
        NavigationStack {
            Form {
                Section(UiMessages.string(.sharedReportedNoteLabel, locale: locale)) {
                    Text(verbatim: note.text)
                    Text(UiMessages.string(.sharedReportedNoteSentWithReport, locale: locale))
                }
                Picker(
                    UiMessages.string(.nativeSwiftModerationReportsReasonField, locale: locale),
                    selection: $reason
                ) {
                    ForEach(nativeProfileReportReasons) { option in
                        Text(UiMessages.string(option.title, locale: locale)).tag(option.value)
                    }
                }
                Section(UiMessages.string(.nativeSwiftDesignSystemComment, locale: locale)) {
                    Self.commentEditor($comment)
                }
                if failed {
                    Text(UiMessages.string(.nativeSwiftDetailReportFailed, locale: locale))
                }
            }
            .disabled(reports.isPending(note))
            .navigationTitle(UiMessages.string(.nativeSwiftDetailReportUser, locale: locale))
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button(UiMessages.string(.commonCancel, locale: locale)) { dismiss() }
                        .disabled(reports.isPending(note))
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button(UiMessages.string(.nativeSwiftCommonContinue, locale: locale)) {
                        verifying = true
                    }
                    .disabled(reports.isPending(note) || !reports.isCurrent)
                }
            }
        }
        .interactiveDismissDisabled(reports.isPending(note))
        .sheet(isPresented: $verifying) {
            NativeTurnstileChallengeView(
                siteKey: AppConfig.shared.requiredTurnstileSiteKey, action: .reportsCreate, baseURL: reports.baseURL
            ) { token in
                guard verifying else { return }
                verifying = false
                Task {
                    if await reports.submit(note, reason: reason, comment: comment, token: token) {
                        dismiss()
                    } else {
                        failed = true
                    }
                }
            }
        }
    }
}
