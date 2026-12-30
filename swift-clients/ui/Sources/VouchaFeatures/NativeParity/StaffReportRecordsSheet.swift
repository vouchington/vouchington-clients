import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

struct StaffReportRecordsSheet: View {
    @Environment(\.locale)
    var nativeUiLocale
    @Environment(\.dismiss)
    var dismiss
    let records: StaffReportRecords

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.md) {
            HStack {
                Text(UiMessages.string(
                    records.source == .copyright
                        ? .nativeCopyrightNoticesStaydownMatches
                        : .extractedModerationUserModNotesPanelModeratorNotes2a4b5ed6,
                    locale: nativeUiLocale
                )).font(.headline)
                Spacer()
                Button(UiMessages.string(.nativeSwiftCommonDone, locale: nativeUiLocale)) { dismiss() }
            }
            if records.canRead {
                ScrollView {
                    VStack(alignment: .leading, spacing: Spacing.md) {
                        ForEach(records.page.items) { row in
                            record(row)
                        }
                        if records.truncated {
                            Text(UiMessages.string(.nativeCopyrightNoticesMoreMatches, locale: nativeUiLocale))
                        }
                        continuation
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                }
            } else {
                Text(UiMessages.string(.nativeSwiftModerationAppealsStaffAccessRequired, locale: nativeUiLocale))
            }
        }
        .padding()
        .task { await records.load() }
        .onDisappear { records.invalidate() }
    }

    private func record(_ row: StaffReportRow) -> some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            Text(verbatim: moderationIdentityLabel(
                displayName: row.name, username: row.username, isDeleted: row.deleted, locale: nativeUiLocale
            )).font(.headline)
            Text(UiMessages.abbreviatedDateTime(row.date, locale: nativeUiLocale)).font(.caption)
            if let notice = row.noticeId, let image = row.imageId {
                Text(UiMessages.string(.nativeCopyrightNoticesCase, parameters: ["id": notice], locale: nativeUiLocale))
                Text(UiMessages.string(.nativeSwiftSettingsImageId, locale: nativeUiLocale))
                Text(verbatim: image)
            }
            if let community = row.community {
                Text(verbatim: community).foregroundStyle(.secondary)
            }
            if let body = row.body {
                Text(verbatim: body)
            }
        }
    }

    @ViewBuilder
    private var continuation: some View {
        if records.page.isLoading {
            ProgressView()
        } else if records.page.lastError != nil {
            Text(UiMessages.string(.nativeSwiftEmptyStateUnableToLoad, locale: nativeUiLocale))
            Button(UiMessages.string(.nativeSwiftModerationReportsTryAgain, locale: nativeUiLocale)) {
                Task { await records.load() }
            }
        } else if records.page.hasMore {
            Button(UiMessages.string(.nativeSwiftCommonLoadMore, locale: nativeUiLocale)) {
                Task { await records.load() }
            }
        } else if records.page.hasLoadedPage, records.page.items.isEmpty {
            Text(UiMessages.string(
                records.source == .copyright ? .nativeCopyrightNoticesNoMatches : .nativeModerationNoModeratorNotes,
                locale: nativeUiLocale
            ))
        }
    }
}
