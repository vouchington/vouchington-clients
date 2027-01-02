import SwiftUI
import UniformTypeIdentifiers
import VouchaDesignSystem
import VouchaLocalization

struct StaffProofPanel: View {
    @Environment(\.locale)
    private var locale
    @State
    var model: StaffProofModel
    @State
    private var choosingFolder = false

    private var previewOnly: Bool {
        #if os(iOS) && !targetEnvironment(macCatalyst)
            ProcessInfo.processInfo.isiOSAppOnMac
        #else
            true
        #endif
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            if let failure = model.failure {
                Text(UiMessages.string(failure, locale: locale))
                Button(UiMessages.string(.sharedProofRetryLoad, locale: locale)) {
                    Task { await model.load() }
                }
            } else if model.token != nil {
                Text(UiMessages.string(.sharedProofHeading, locale: locale)).font(Typography.headline)
                Text(UiMessages.string(.sharedProofPrivacy, locale: locale))
                ForEach(model.ratings, id: \.topicId) { rating in
                    Text(verbatim: rating.topic.name).bold()
                    Text(UiMessages.string(
                        .nativeSwiftReviewDisputesRating,
                        parameters: ["rating": UiMessages.number(rating.rating, locale: locale)], locale: locale
                    ))
                }
                ForEach(Array((model.experience ?? []).enumerated()), id: \.offset) { _, row in
                    Text(UiMessages.string(row.label, locale: locale)).bold()
                    Text(verbatim: row.value.display(locale: locale))
                }
                if previewOnly {
                    Button(UiMessages.string(.nativeSwiftMarkdownEditorPreview, locale: locale)) {
                        Task { await model.openPreview() }
                    }
                    if let preview = model.preview {
                        Image(decorative: preview.image, scale: 1)
                            .resizable().scaledToFit()
                            .accessibilityLabel(UiMessages.string(.sharedProofHeading, locale: locale))
                        if preview.count > 1 {
                            Stepper(
                                value: Binding(get: { preview.page }, set: model.selectPage),
                                in: 1 ... preview.count
                            ) {
                                Text(UiMessages.number(preview.page, locale: locale))
                            }
                        }
                    }
                } else {
                    Button(UiMessages.string(.sharedProofDownload, locale: locale)) { choosingFolder = true }
                }
                if model.mayVerify {
                    Button(UiMessages.string(.sharedProofVerify, locale: locale)) {
                        Task { await model.verify() }
                    }
                    .disabled(!model.canVerify)
                }
                if model.needsRefresh {
                    Button(UiMessages.string(.sharedProofRefreshPostDetails, locale: locale)) {
                        Task { await model.refresh() }
                    }
                }
            }
            if model.busy { ProgressView() }
        }
        .disabled(model.busy || choosingFolder)
        .task { await model.load() }
        .onDisappear { model.close() }
        #if os(iOS) && !targetEnvironment(macCatalyst)
            .fileImporter(isPresented: $choosingFolder, allowedContentTypes: [.folder]) { result in
                guard !previewOnly, case let .success(folder) = result else { return }
                Task {
                    await model.download { bytes in
                        guard folder.startAccessingSecurityScopedResource()
                        else { throw CocoaError(.fileWriteNoPermission) }
                        defer { folder.stopAccessingSecurityScopedResource() }
                        try Self.save(bytes, to: folder)
                    }
                }
            }
        #endif
    }

    #if os(iOS) && !targetEnvironment(macCatalyst)
        static func save(_ data: Data, to directory: URL) throws {
            let type: UTType = if data.starts(with: "%PDF-".utf8) {
                .pdf
            } else if data.starts(with: [0xFF, 0xD8, 0xFF]) {
                .jpeg
            } else if data.starts(with: [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) {
                .png
            } else {
                .data
            }
            let destination = directory.appendingPathComponent("proof-" + UUID().uuidString)
                .appendingPathExtension(type.preferredFilenameExtension ?? "bin")
            try data.write(to: destination, options: .withoutOverwriting)
        }
    #endif
}
