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
                Button(UiMessages.string(.sharedProofDownload, locale: locale)) { choosingFolder = true }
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
        .fileImporter(isPresented: $choosingFolder, allowedContentTypes: [.folder]) { result in
            guard case let .success(folder) = result else { return }
            Task {
                await model.download { bytes in
                    guard folder.startAccessingSecurityScopedResource()
                    else { throw CocoaError(.fileWriteNoPermission) }
                    defer { folder.stopAccessingSecurityScopedResource() }
                    try Self.save(bytes, to: folder)
                }
            }
        }
    }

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
}
