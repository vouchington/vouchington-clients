import Observation
import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

struct NativeWebResult: Decodable, Identifiable {
    struct Address: Decodable {
        let id: String
        let url: String
    }

    let url: Address
    private let snippet: String?
    var displaySnippet: String? {
        snippet?.replacingOccurrences(of: "⟦MARK⟧", with: "")
            .replacingOccurrences(of: "⟦/MARK⟧", with: "")
    }

    var id: String {
        url.id
    }

    var destination: URL? {
        guard let result = URL(string: url.url), let scheme = result.scheme?.lowercased(),
              ["https", "http"].contains(scheme), result.host != nil else { return nil }
        return result
    }
}

@MainActor
@Observable
final class NativeWebResults {
    var selected = false
    private(set) var query = ""
    private(set) var pages = CursorPaginationState<NativeWebResult>()

    func reset() {
        pages.reset()
        query = ""
    }

    func load(query: String, client: APIClient) async {
        guard selected, !query.isEmpty, self.query.isEmpty || self.query == query,
              let request = pages.beginNextPage() else { return }
        self.query = query
        do {
            let response: Page<NativeWebResult> = try await client.send(
                .webSearch(query: query, limit: 10, after: request.cursor)
            )
            try Task.checkCancellation()
            let cursor = response.pageInfo.endCursor
            pages.complete(
                request, items: response.results.filter { $0.destination != nil }, endCursor: cursor,
                hasNextPage: response.pageInfo.hasNextPage && cursor?.isEmpty == false && cursor != request.cursor
            )
        } catch {
            if Task.isCancelled {
                pages.cancel(request)
            } else {
                pages.fail(request, error: error as? VouchaError ?? .api(statusCode: 0, preconditionCode: nil))
            }
        }
    }
}

struct NativeWebResultsView: View {
    @Environment(\.locale)
    private var locale
    let results: NativeWebResults
    let client: APIClient

    private func recovery(_ error: VouchaError) -> UiMessageKey {
        if case .network = error { return .extractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233 }
        switch error.apiStatusCode ?? 0 {
        case 408: return .extractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233
        case 429: return .sharedRateLimitRetryLater
        case 500 ... 599: return .extractedCommunitiesPersonalEvalsUnavailable
        default: return .nativeCommonSomethingWentWrong
        }
    }

    var body: some View {
        ForEach(results.pages.items) { item in
            if let url = item.destination {
                Link(destination: url) {
                    VStack(alignment: .leading) {
                        Text(verbatim: UiMessages.string(.verbatim(item.url.url), locale: locale))
                        if let snippet = item.displaySnippet {
                            Text(verbatim: UiMessages.string(.verbatim(snippet), locale: locale))
                                .foregroundStyle(.secondary)
                        }
                    }
                }
            }
        }
        if results.pages.isLoading {
            ProgressView()
        } else if results.pages.lastError != nil || results.pages.hasLoadedPage && results.pages.hasMore {
            if let error = results.pages.lastError {
                Text(UiMessages.string(recovery(error), locale: locale))
                    .foregroundStyle(.secondary)
            }
            Button(UiMessages.string(
                results.pages.lastError == nil ? .nativeSwiftCommonLoadMore : .nativeCommonRetry, locale: locale
            )) {
                Task { await results.load(query: results.query, client: client) }
            }
        } else if results.pages.hasLoadedPage, results.pages.items.isEmpty {
            NativeRowsSurface(rows: [], state: .loaded, retry: nil)
        }
    }
}
