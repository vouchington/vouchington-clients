import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization

struct CommunitySlotControl: View {
    @Environment(\.locale) private var locale
    let client: APIClient
    let slug: String
    @State private var presented = false

    var body: some View {
        Button(UiMessages.string(.extractedCommunitiesClassifierSlotTitle, locale: locale)) {
            presented = true
        }
        .sheet(isPresented: $presented) {
            CommunitySlotSheet(model: CommunityClassifierSlotModel(client: client, slug: slug), presented: $presented)
        }
    }
}

struct CommunitySlotSheet: View {
    @Environment(\.locale) private var locale
    @State var model: CommunityClassifierSlotModel
    @Binding var presented: Bool

    var body: some View {
        NavigationStack {
            ScrollView {
                VStack(alignment: .leading, spacing: Spacing.md) {
                    if model.busy { ProgressView() }
                    if let notice = model.notice {
                        Text(UiMessages.string(notice, locale: locale))
                    }
                    if let readNotice = model.readNotice {
                        Text(UiMessages.string(readNotice, locale: locale))
                    }
                    if model.evalsEnabled { PersonalEvalControl(client: model.client, slug: model.slug) }
                    if let slot = model.slot { controls(slot) }
                    Button(UiMessages.string(.moderationPenaltyReviewsRefresh, locale: locale)) {
                        Task { await model.refresh() }
                    }
                    .disabled(model.busy || model.sessionEnded)
                }
                .padding()
            }
            .navigationTitle(UiMessages.string(.extractedCommunitiesClassifierSlotTitle, locale: locale))
            .toolbar {
                Button(UiMessages.string(.nativeSwiftCommonDone, locale: locale)) { presented = false }
            }
        }
        .onChange(of: model.sessionEnded, initial: true) { _, ended in
            if ended { presented = false }
        }
        .task { await model.refresh() }
        .confirmationDialog(
            UiMessages.string(.extractedCommunitiesClassifierSlotTitle, locale: locale),
            isPresented: Binding(get: { model.pending != nil }, set: { if !$0 { model.pending = nil } }),
            presenting: model.pending
        ) { change in
            Button(changeLabel(change), role: .destructive) { Task { await model.save(change) } }
            Button(UiMessages.string(.nativeSwiftCommonCancel, locale: locale), role: .cancel) {}
        } message: { change in
            Text(UiMessages.string(
                change == .release ? .extractedCommunitiesClassifierSlotReleaseWarning
                    : .extractedCommunitiesClassifierSlotMoveWarning, locale: locale
            ))
        }
    }

    private func changeLabel(_ change: SlotChange) -> String {
        if case let .move(source) = change {
            return UiMessages.string(
                .extractedCommunitiesClassifierSlotMoveLabel, parameters: ["slug": source], locale: locale
            )
        }
        return UiMessages.string(.extractedCommunitiesClassifierSlotRelease, locale: locale)
    }

    @ViewBuilder
    func controls(_ slot: CommunityClassifierSlot) -> some View {
        Text(UiMessages.string(slot.status, locale: locale))
        Text(UiMessages.string(.message(
            .extractedCommunitiesClassifierSlotUsage,
            numberParameters: ["used": Double(slot.used), "limit": Double(slot.limit)]
        ), locale: locale))
        if let explanation = slot.explanation { Text(UiMessages.string(explanation, locale: locale)) }
        if slot.canClaim {
            Button(UiMessages.string(.extractedCommunitiesClassifierSlotClaim, locale: locale)) {
                Task { await model.save(.claim) }
            }
        }
        if slot.canRelease {
            Button(changeLabel(.release)) { model.pending = .release }
        }
        if slot.canMove {
            ForEach(slot.moveSources, id: \.slug) { source in
                Button(changeLabel(.move(source.slug))) { model.pending = .move(source.slug) }
            }
        }
    }
}
