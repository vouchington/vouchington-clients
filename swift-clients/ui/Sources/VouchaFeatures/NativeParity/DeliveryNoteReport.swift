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
    private(set) var failures: [String: UiMessageKey] = [:]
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
        guard isCurrent, !note.deliveryId.isEmpty, !note.senderId.isEmpty,
              !isReported(note), pending.insert(note.deliveryId).inserted else { return false }
        defer { pending.remove(note.deliveryId) }
        guard !token.trimmed.isEmpty else {
            failures[note.deliveryId] = .extractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96
            return false
        }
        failures[note.deliveryId] = nil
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
            if isCurrent { failures[note.deliveryId] = Self.failure(for: error) }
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

struct DeliveryNoteReportSheet<Challenge: View>: View {
    let challenge: (@escaping (String) -> Void) -> Challenge

    @Environment(\.locale)
    private var locale
    @Environment(\.dismiss)
    private var dismiss
    let note: DeliveryNote
    let reports: DeliveryNoteReports
    @State private var reason = "spam"
    @State private var comment = ""
    @State private var verifying = false
    var inspectionDidAppear: ((Self) -> Void)?

    init(
        note: DeliveryNote,
        reports: DeliveryNoteReports,
        challenge: @escaping (@escaping (String) -> Void) -> Challenge
    ) {
        self.note = note
        self.reports = reports
        self.challenge = challenge
    }

    init(note: DeliveryNote, reports: DeliveryNoteReports) where Challenge == NativeTurnstileChallengeView {
        self.init(note: note, reports: reports) { completion in
            NativeTurnstileChallengeView(
                siteKey: AppConfig.shared.requiredTurnstileSiteKey, action: .reportsCreate,
                baseURL: reports.baseURL, onToken: completion
            )
        }
    }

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
                if let failure = reports.failures[note.deliveryId] {
                    Text(UiMessages.string(failure, locale: locale))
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
        .onAppear { inspectionDidAppear?(self) }
        .interactiveDismissDisabled(reports.isPending(note))
        .sheet(isPresented: $verifying) {
            challenge { token in
                guard verifying else { return }
                verifying = false
                Task {
                    if await reports.submit(note, reason: reason, comment: comment, token: token) {
                        dismiss()
                    }
                }
            }
        }
    }
}
