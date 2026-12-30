import SwiftUI
import UniformTypeIdentifiers
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization

struct AuthorProofPanel: View {
    @Environment(\.locale)
    private var locale
    @State
    var model: AuthorProofModel

    var body: some View {
        @Bindable var model = model
        VStack(alignment: .leading, spacing: Spacing.sm) {
            Text(UiMessages.string(.sharedProofHeading, locale: locale)).font(Typography.headline)
            Text(UiMessages.string(.sharedProofPrivacy, locale: locale))
            if let message = model.message {
                Text(UiMessages.string(message, locale: locale))
            }
            if model.loadFailed {
                Text(UiMessages.string(.sharedProofLoadFailed, locale: locale))
                Button(UiMessages.string(.sharedProofRetryLoad, locale: locale)) {
                    Task { await model.load() }
                }
            } else if let status = model.status {
                controls(status)
            }
            if model.busy { ProgressView() }
        }
        .disabled(model.busy)
        .task { await model.load() }
        .onDisappear { model.clear() }
        .fileImporter(isPresented: $model.choosingFile, allowedContentTypes: [.png, .jpeg, .pdf]) { result in
            if case let .success(url) = result { Task { await model.select(url) } }
        }
        .confirmationDialog(
            UiMessages.string(.sharedProofRemove, locale: locale),
            isPresented: $model.confirmingRemoval, titleVisibility: .visible
        ) {
            Button(UiMessages.string(.sharedProofRemove, locale: locale), role: .destructive) {
                Task { await model.remove() }
            }
            Button(UiMessages.string(.commonCancel, locale: locale), role: .cancel) {}
        }
    }

    @ViewBuilder
    private func controls(_ status: AuthorProofStatus) -> some View {
        if let deadline = status.proofRequestedUntil {
            Text(UiMessages.string(UiMessage(
                .sharedProofRequestedUntil,
                dateParameters: ["deadline": .init(deadline, dateStyle: .abbreviated, timeStyle: .standard)]
            ), locale: locale))
        }
        Text(UiMessages.string(status.hasProof ? .sharedProofAttached : .sharedProofNone, locale: locale))
        if status.legalHold { Text(UiMessages.string(.sharedProofHoldBlocks, locale: locale)) }
        if !status.hasProof {
            Button(UiMessages.string(.sharedProofFileLabel, locale: locale)) { model.chooseFile() }
            Button(UiMessages.string(.sharedProofUpload, locale: locale)) {
                Task { await model.upload() }
            }
            .disabled(model.selection == nil)
        } else if !status.legalHold {
            Button(UiMessages.string(.sharedProofRemove, locale: locale), role: .destructive) {
                model.confirmingRemoval = true
            }
        }
    }
}
