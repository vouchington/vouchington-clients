import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

@Observable
@MainActor
final class PendingTopicClaimsModel {
    struct Claim: Decodable, Identifiable {
        let id: String
        let topicName: String
        let claimedRole: String
        let claimantIsDeleted: Bool
        let claimantDisplayName: String?
        let claimantUsername: String?
        let evidence: String
    }

    private struct Response: Decodable {
        let claims: [Claim]
        let pageInfo: Page<Claim>.PageInfo
    }

    var pages = CursorPaginationState<Claim>()

    func load(_ client: APIClient) async {
        guard let request = pages.beginNextPage() else { return }
        let epoch = client.sessionEpoch
        do {
            let result: Response = try await client.send(.pendingTopicClaims(after: request.cursor))
            guard client.sessionEpoch == epoch, !Task.isCancelled else {
                pages.cancel(request)
                return
            }
            let cursor = result.pageInfo.endCursor
            pages.complete(
                request, items: result.claims, endCursor: cursor,
                hasNextPage: result.pageInfo.hasNextPage && cursor?.isEmpty == false && cursor != request.cursor
            )
        } catch {
            if Task.isCancelled || client.sessionEpoch != epoch || error is CancellationError {
                pages.cancel(request)
            } else {
                pages.fail(request, error: error as? VouchaError ?? .unexpected(error.localizedDescription))
            }
        }
    }
}

struct NativePendingTopicClaims: View {
    @Environment(\.locale)
    private var locale
    @State
    private var presented = false
    let client: APIClient

    var body: some View {
        Button(UiMessages.string(.extractedIntentsProductOtherTopicClaims105cfd52, locale: locale)) {
            presented = true
        }
        .sheet(isPresented: $presented) {
            PendingTopicClaimsList(client: client)
        }
    }
}

struct PendingTopicClaimsList: View {
    @Environment(\.locale)
    private var locale
    @State
    var model = PendingTopicClaimsModel()
    let client: APIClient

    var body: some View {
        ScrollView {
            LazyVStack(alignment: .leading, spacing: Spacing.md) {
                Text(UiMessages.string(.extractedIntentsProductOtherTopicClaims105cfd52, locale: locale))
                    .font(.headline)
                ForEach(model.pages.items) { claim in
                    VStack(alignment: .leading) {
                        Text(verbatim: claim.topicName).bold()
                        Text(verbatim: moderationIdentityLabel(
                            displayName: claim.claimantDisplayName, username: claim.claimantUsername,
                            isDeleted: claim.claimantIsDeleted, locale: locale
                        ))
                        Text(verbatim: claim.claimedRole)
                        Text(verbatim: claim.evidence)
                    }
                }
                if model.pages.isLoading, !model.pages.hasLoadedPage {
                    ProgressView()
                }
                if model.pages.hasLoadedPage, model.pages.items.isEmpty, !model.pages.hasMore {
                    Text(UiMessages.string(.nativeSwiftRouteSurfaceNoResults, locale: locale))
                }
                HybridPaginationControl(
                    hasMore: model.pages.hasMore,
                    isLoading: model.pages.isLoading,
                    hasError: model.pages.lastError != nil,
                    accessibilityIdentifier: "topic-claims-pagination"
                ) {
                    await model.load(client)
                }
            }
            .padding()
        }
        .safeAreaInset(edge: .top) { StaffDetailDismissButton() }
        .task {
            if !model.pages.hasLoadedPage, model.pages.lastError == nil { await model.load(client) }
        }
        .onDisappear { model.pages.reset() }
    }
}
