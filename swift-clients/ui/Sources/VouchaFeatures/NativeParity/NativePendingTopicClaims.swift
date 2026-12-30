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
    var unavailableTopic: String?
    private var retiredIDs: Set<String> = []
    let verified: Bool
    private(set) var owner: UInt64?

    init(verified: Bool = false) {
        self.verified = verified
    }

    func clear() {
        pages.reset()
        owner = nil
        unavailableTopic = nil
        retiredIDs.removeAll()
    }

    func retire(id: String, unavailable: Bool = false) {
        if unavailable {
            unavailableTopic = pages.items.first { $0.id == id }?.topicName
        }
        retiredIDs.insert(id)
        pages.remove { $0.id == id }
    }

    func load(_ client: APIClient) async {
        let epoch = client.sessionEpoch
        if owner != epoch { clear() }
        owner = epoch
        guard let request = pages.beginNextPage() else { return }
        do {
            let result: Response = try await client.send(
                .pendingTopicClaims(after: request.cursor, verifiedOnly: verified), expectedSessionEpoch: epoch
            )
            guard client.sessionEpoch == epoch, !Task.isCancelled else {
                pages.cancel(request)
                return
            }
            let cursor = result.pageInfo.endCursor
            pages.complete(
                request, items: result.claims.filter { !retiredIDs.contains($0.id) }, endCursor: cursor,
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
    @State
    private var verified = false
    let client: APIClient

    var body: some View {
        Button(UiMessages.string(.extractedIntentsProductOtherTopicClaims105cfd52, locale: locale)) {
            presented = true
        }
        .sheet(isPresented: $presented) {
            Picker(
                UiMessages.string(.extractedIntentsProductOtherTopicClaims105cfd52, locale: locale),
                selection: $verified
            ) {
                Text(UiMessages.string(.nativeSwiftImportExportPending, locale: locale)).tag(false)
                Text(UiMessages.string(.nativeSwiftCommonVerified, locale: locale)).tag(true)
            }
            .pickerStyle(.segmented)
            .padding()
            PendingTopicClaimsList(model: PendingTopicClaimsModel(verified: verified), client: client)
                .id(verified)
                .id(client.sessionEpoch)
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
                        StaffClaimActions(model: model, client: client, id: claim.id)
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
        .safeAreaInset(edge: .top) {
            VStack {
                StaffDetailDismissButton()
                if let topic = model.unavailableTopic {
                    HStack {
                        VStack(alignment: .leading) {
                            Text(UiMessages.string(.nativeSwiftReviewDisputesClaim, locale: locale))
                            Text(verbatim: topic).bold()
                            Text(UiMessages.string(.nativeSwiftRouteSurfaceUnavailable, locale: locale))
                        }
                        Spacer()
                        Button(UiMessages.string(.nativeCommonOk, locale: locale)) {
                            model.unavailableTopic = nil
                        }
                    }
                    .padding(.horizontal)
                }
            }
        }
        .task {
            if !model.pages.hasLoadedPage, model.pages.lastError == nil { await model.load(client) }
        }
        .onDisappear { model.clear() }
    }
}
