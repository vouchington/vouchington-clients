import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization

struct PublicSearchListView: View {
    @Environment(\.dismiss)
    private var dismiss
    @Environment(\.locale)
    private var locale
    @State
    private var viewModel: ListsViewModel
    let list: NativeRouteDestinationRow

    init(client: APIClient, list: NativeRouteDestinationRow) {
        self.list = list
        _viewModel = State(initialValue: ListsViewModel(client: client, publicListId: list.id))
    }

    var body: some View {
        NavigationStack {
            ScrollView {
                SelectedListItems(viewModel: viewModel, isStaffViewer: false)
                    .padding(Spacing.md)
            }
            .navigationTitle(Text(verbatim: list.title))
            .toolbar {
                Button(UiMessages.string(.nativeSwiftCommonDone, locale: locale)) { dismiss() }
            }
            .task { await viewModel.loadItems() }
        }
    }
}
