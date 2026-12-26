import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// Unfollow and unsubscribe, listed above the followed posts. Hidden while there is nothing to manage.
struct ExperienceSeriesRelationshipsSection: View {
    @Environment(\.locale)
    private var nativeUiLocale
    @State
    private var model: ExperienceSeriesRelationshipsModel

    init(client: APIClient) {
        _model = State(initialValue: ExperienceSeriesRelationshipsModel(client: client))
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            let loadFailed = model.pagination.lastError != nil
            if loadFailed || !model.rows.isEmpty || model.pagination.hasLoadedPage && model.pagination.hasMore {
                Text(UiMessages.string(.sharedExperienceSeriesManagement, locale: nativeUiLocale))
                    .font(Typography.headline)
                    .accessibilityAddTraits(.isHeader)
                ForEach(Array(model.rows.enumerated()), id: \.element.id) { index, row in
                    relationshipRow(row, number: index + 1)
                }
            }
            if let message = loadFailed ? UiVerbatimText.message(.nativeCommonSomethingWentWrong) : model.errorMessage {
                Text(UiMessages.string(message, locale: nativeUiLocale))
                    .font(Typography.caption)
                    .foregroundStyle(Colors.negativeVote)
            }
            HybridPaginationControl(
                hasMore: model.pagination.hasLoadedPage && model.pagination.hasMore,
                isLoading: model.pagination.isLoading,
                hasError: loadFailed,
                accessibilityIdentifier: "experience-series-pagination"
            ) {
                await model.loadNextPage()
            }
        }
        .task {
            if !model.pagination.hasLoadedPage {
                await model.loadNextPage()
            }
        }
    }

    private func relationshipRow(_ row: ExperienceSeriesRelationship, number: Int) -> some View {
        VStack(alignment: .leading, spacing: Spacing.xs) {
            HStack(alignment: .firstTextBaseline, spacing: Spacing.xs) {
                Text(verbatim: UiMessages.number(number, locale: nativeUiLocale))
                Text(verbatim: UiMessages.string(title(row), locale: nativeUiLocale))
                    .authoredContentLanguage(
                        declared: row.declaredLanguage, detected: row.linguaRsDetectedLanguage
                    )
            }
            .font(Typography.subheadline.weight(.semibold))
            .accessibilityElement(children: .combine)
            .accessibilityAddTraits(.isHeader)
            if let date = row.followedAt {
                removal(row, "follow", .sharedExperienceSeriesUnfollow, since: date)
            }
            if let date = row.subscribedAt {
                removal(row, "subscribe", .sharedExperienceSeriesUnsubscribe, since: date)
            }
        }
        .padding(Spacing.md)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Colors.background.opacity(0.75))
        .clipShape(RoundedRectangle(cornerRadius: 8, style: .continuous))
    }

    private func title(_ row: ExperienceSeriesRelationship) -> UiVerbatimText {
        row.title.map(UiVerbatimText.userContent) ?? .message(.sharedExperienceSeriesUnavailable)
    }

    private func removal(
        _ row: ExperienceSeriesRelationship, _ predicate: String, _ label: UiMessageKey, since date: Date
    ) -> some View {
        HStack(spacing: Spacing.sm) {
            Button(UiMessages.string(label, locale: nativeUiLocale)) {
                Task { await model.remove(id: row.id, predicate: predicate) }
            }
            .buttonStyle(.bordered)
            .disabled(model.isRemoving)
            Text(verbatim: UiMessages.abbreviatedDateTime(date, locale: nativeUiLocale))
                .font(Typography.caption)
                .foregroundStyle(Colors.secondaryLabel)
        }
    }
}
