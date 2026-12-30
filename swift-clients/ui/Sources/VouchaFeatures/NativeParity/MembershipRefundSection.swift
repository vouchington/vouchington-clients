import SwiftUI
import VouchaAPI
import VouchaLocalization
import VouchaModels

struct MembershipRefundSection: View {
    let model: MembershipRefundReview
    @Environment(\.locale) private var locale

    var body: some View {
        if model.current {
            Section {
                Button(UiMessages.string(
                    model.message == nil || model.message == .sharedMembershipRefundClosed
                        ? .extractedAdminMembershipRefundPanelMembershipRefunds9b8009ac
                        : .extractedAdminMembershipRefundPanelRetry, locale: locale
                )) { Task { await model.load() } }
                    .disabled(model.busy)
                if model.busy { ProgressView() }
                if let message = model.message {
                    Text(verbatim: model.refusal ?? UiMessages.string(message, locale: locale))
                }
                if model.loaded, model.message == nil, model.operations.isEmpty {
                    Text(verbatim: UiMessages.string(.nativeSwiftRouteSurfaceNoResults, locale: locale))
                }
                ForEach(model.operations) { operation in
                    RefundOperationRow(model: model, operation: operation, revision: model.revision)
                }
                .id(model.revision)
            } header: {
                Text(verbatim: UiMessages.string(
                    .extractedAdminMembershipRefundPanelMembershipRefunds9b8009ac, locale: locale
                ))
            }
        }
    }
}

private struct RefundOperationRow: View {
    let model: MembershipRefundReview
    let operation: MembershipRefundOperation
    let revision: UUID
    @Environment(\.locale) private var locale
    @State private var reason: RefundResolution?
    @State private var confirming = false

    private func text(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: locale)
    }

    private var warning: UiVerbatimText {
        .message(operation.cancellationPending ? .sharedMembershipRefundDrop : .sharedMembershipRefundOpen)
    }

    var body: some View {
        VStack(alignment: .leading) {
            Text(verbatim: UiMessages.string(.protocolValue(operation.id), locale: locale))
            Text(operation.requestedAt, format: .dateTime.year().month().day().hour().minute())
            Text(verbatim: text(operation.stopped ? .sharedMembershipRefundStopped : .sharedMembershipRefundOpen))
            if operation.cancellationPending {
                Text(verbatim: UiMessages.string(warning, locale: locale)).foregroundStyle(.red)
            }
            if let amount = operation.amount.knownCurrencyMajorUnitDecimal {
                let value = UiVerbatimText.verbatim(UiMessages.currency(
                    amount, code: operation.amount.currency.uppercased(), locale: locale
                ))
                Text(verbatim: UiMessages.string(value, locale: locale))
                resolution(value)
            } else {
                Text(verbatim: text(.extractedAdminMembershipRefundPanelChargesUnavailable))
            }
        }
    }

    private func resolution(_ value: UiVerbatimText) -> some View {
        Group {
            Picker(text(.sharedMembershipRefundResolution), selection: $reason) {
                Text(verbatim: text(.sharedMembershipRefundChoose)).tag(RefundResolution?.none)
                Text(verbatim: text(.sharedMembershipRefundOutside)).tag(Optional(RefundResolution.outside))
                Text(verbatim: text(.sharedMembershipRefundDispute)).tag(Optional(RefundResolution.dispute))
                Text(verbatim: text(.sharedMembershipRefundOther)).tag(Optional(RefundResolution.other))
            }
            Button(text(.sharedMembershipRefundClose), role: .destructive) { confirming = true }
                .disabled(reason == nil || model.busy)
                .alert(text(.sharedMembershipRefundClose), isPresented: $confirming) {
                    Button(text(.nativeSwiftCommonCancel), role: .cancel) {}
                    Button(text(.nativeSwiftCommonConfirm), role: .destructive) {
                        guard let reason else { return }
                        Task { await model.close(operation, reason: reason, revision: revision) }
                    }
                } message: {
                    Text(verbatim: UiMessages.string(
                        .joined([.joined([value, .protocolValue(operation.id)]), warning], separator: "\n"),
                        locale: locale
                    ))
                }
        }
    }
}
