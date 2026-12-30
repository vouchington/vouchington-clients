import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct StaffClassifierButton: View {
    let client: APIClient
    @Environment(\.locale) private var locale
    @State private var presented = false

    var body: some View {
        Button(UiMessages.string(.evalsClassifier, locale: locale)) { presented = true }
            .sheet(isPresented: $presented) {
                StaffClassifierList(model: StaffClassifierListModel(client: client))
            }
    }
}

@Observable
@MainActor
final class StaffClassifierListModel {
    private let client: APIClient
    private let epoch: UInt64
    private(set) var page = CursorPaginationState<StaffClassifier>()

    init(client: APIClient) {
        self.client = client
        epoch = client.sessionEpoch
    }

    func load() async {
        guard epoch == client.sessionEpoch else {
            page.reset()
            return
        }
        guard let request = page.beginNextPage() else { return }
        do {
            let response: Page<StaffClassifier> = try await client.send(.staffClassifiers(after: request.cursor))
            guard epoch == client.sessionEpoch else {
                page.reset()
                return
            }
            try Task.checkCancellation()
            let info = response.pageInfo
            page.complete(
                request, items: response.results, endCursor: info.endCursor,
                hasNextPage: info.hasNextPage && info.endCursor != nil && info.endCursor != request.cursor
            )
        } catch {
            if epoch != client.sessionEpoch {
                page.reset()
            } else if Task.isCancelled {
                page.cancel(request)
            } else {
                page.fail(request, error: error as? VouchaError ?? .api(statusCode: 0, preconditionCode: nil))
            }
        }
    }

    func clear() {
        page.reset()
    }
}

struct StaffClassifierList: View {
    @State var model: StaffClassifierListModel
    @Environment(\.locale) private var locale
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        NavigationStack {
            List {
                ForEach(model.page.items) { classifier in
                    VStack(alignment: .leading) {
                        Text(UiMessages.string(.verbatim(classifier.slug), locale: locale)).font(.headline)
                        if let prompt = classifier.activePromptVersion {
                            Text(UiMessages.string(.verbatim(prompt.modelName), locale: locale))
                        } else {
                            Text(UiMessages.string(.evalsNoActivePromptForThisClassifier, locale: locale))
                        }
                    }
                }
                if let error = model.page.lastError {
                    ErrorStateView(error: error) { await model.load() }
                } else if model.page.isLoading {
                    ProgressView()
                } else if model.page.hasMore {
                    Button(UiMessages.string(.nativeSwiftCommonLoadMore, locale: locale)) {
                        Task { await model.load() }
                    }
                } else if model.page.hasLoadedPage, model.page.items.isEmpty {
                    Text(UiMessages.string(.nativeSwiftRouteSurfaceNoResults, locale: locale))
                }
            }
            .navigationTitle(UiMessages.string(.evalsClassifier, locale: locale))
            .toolbar {
                Button(UiMessages.string(.nativeSwiftCommonDone, locale: locale)) { dismiss() }
            }
        }
        .task { if !model.page.hasLoadedPage { await model.load() } }
        .onDisappear { model.clear() }
    }
}
