import SwiftUI
import VouchaAPI
import VouchaLocalization
import VouchaModels

struct StripeReviewsEntry: View {
    let client: APIClient
    @State private var showing = false
    @Environment(\.locale) private var locale

    var body: some View {
        Button(UiMessages.string(.message(.sharedMembershipStripeReviewTitle), locale: locale)) {
            showing = true
        }
        .sheet(isPresented: $showing) {
            StripeReviewsSurface(model: StripeReviewsViewModel(client: client))
        }
    }
}

struct StripeReviewsSurface: View {
    @State var model: StripeReviewsViewModel
    @Environment(\.locale) private var locale
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            Form {
                if model.busy { ProgressView() }
                if let notice = model.notice { Text(verbatim: UiMessages.string(notice, locale: locale)) }
                if let review = model.detail {
                    detail(review)
                } else {
                    Button(string(.nativeSwiftModerationReportsReviewQueueRefresh)) {
                        Task { await model.load() }
                    }
                    if model.rows.isEmpty, model.after == nil, !model.busy, model.notice == nil {
                        Text(verbatim: string(.sharedMembershipStripeReviewEmpty))
                    }
                    ForEach(model.rows) { row in
                        Button(invoice(row)) { Task { await model.select(row) } }
                    }
                    if model.after != nil {
                        Button(string(.nativeSwiftCommonLoadMore)) { Task { await model.load(more: true) } }
                    }
                }
            }
            .disabled(model.busy)
            .navigationTitle(string(.sharedMembershipStripeReviewTitle))
            .toolbar {
                Button(string(.nativeCommonDone)) { dismiss() }.disabled(model.busy)
            }
        }
        .interactiveDismissDisabled(model.busy)
        .task { await model.load() }
        .onDisappear { model.invalidate() }
    }

    @ViewBuilder
    private func detail(_ review: StripePurchaseReview) -> some View {
        Section {
            Text(verbatim: invoice(review))
            Text(verbatim: string(.sharedMembershipStripeReviewCollision, [
                "date": UiMessages.date(
                    review.collisionAt,
                    date: .abbreviated,
                    time: .shortened,
                    locale: locale,
                    timeZone: .current
                )
            ]))
            Text(verbatim: string(
                review
                    .winningSourceKind == "family" ? .sharedMembershipStripeReviewFamily :
                    .sharedMembershipStripeReviewDirect,
                ["plan": string(review.winningPlan == "plus" ? .nativeSwiftMembershipPlus : .nativeSwiftMembershipPro)]
            ))
            Text(verbatim: string(.sharedMembershipStripeReviewLines, [
                "mapped": UiMessages.number(review.mappedMembershipLineCount, locale: locale),
                "total": UiMessages.number(review.invoiceLineCount, locale: locale)
            ]))
        }
        if model.decision != .dismiss {
            Section {
                field(.sharedMembershipStripeReviewPrice, $model.draft.price)
                field(.sharedMembershipStripeReviewAmount, $model.draft.amount)
                field(.sharedMembershipStripeReviewCurrency, $model.draft.currency)
                field(.sharedMembershipStripeReviewStart, $model.draft.start)
                field(.sharedMembershipStripeReviewEnd, $model.draft.end)
            }
        }
        if let decision = model.decision {
            Text(verbatim: string(.sharedMembershipStripeReviewReview))
            Button(string(decision.label), role: .destructive) { Task { await model.confirm() } }
        } else {
            Button(string(.sharedMembershipStripeReviewCreate)) { model.prepare(.create) }
            Button(string(.sharedMembershipStripeReviewDismiss)) { model.prepare(.dismiss) }
        }
        Button(string(.commonCancel)) { model.cancel() }
    }

    @ViewBuilder
    private func field(_ key: UiMessageKey, _ value: Binding<String>) -> some View {
        if model.decision == nil {
            TextField(string(key), text: value).autocorrectionDisabled()
        } else {
            LabeledContent(string(key)) { Text(verbatim: value.wrappedValue) }
        }
    }

    private func invoice(_ review: StripePurchaseReview) -> String {
        string(.sharedMembershipStripeReviewInvoice, ["id": review.originatingInvoiceId])
    }

    private func string(_ key: UiMessageKey, _ parameters: [String: String] = [:]) -> String {
        UiMessages.string(.message(key, parameters: parameters), locale: locale)
    }
}
