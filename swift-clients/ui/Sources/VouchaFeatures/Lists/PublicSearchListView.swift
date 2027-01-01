import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization

extension NativeRouteSurfaceViewModel {
    var listViewerId: String? {
        isSignedIn ? currentUserId : nil
    }
}

struct PublicSearchListView: View {
    @Environment(\.dismiss)
    private var dismiss
    @Environment(\.locale)
    private var locale
    @State
    private var viewModel: ListsViewModel
    @State
    private var follow: PublicListFollow?
    let list: NativeRouteDestinationRow

    init(
        client: APIClient, list: NativeRouteDestinationRow, viewerId: String? = nil,
        onChange: @escaping (Bool) -> Void = { _ in }
    ) {
        _follow = State(initialValue: viewerId.map {
            PublicListFollow(session: ListFollowSession(client: client, viewerId: $0), id: list.id, onChange: onChange)
        })
        self.list = list
        _viewModel = State(initialValue: ListsViewModel(client: client, publicListId: list.id))
    }

    var body: some View {
        NavigationStack {
            ScrollView {
                if let follow {
                    PublicListFollowButton(model: follow)
                }
                SelectedListItems(viewModel: viewModel, isStaffViewer: false)
                    .padding(Spacing.md)
            }
            .navigationTitle(Text(verbatim: list.title))
            .toolbar {
                Button(UiMessages.string(.nativeSwiftCommonDone, locale: locale)) { dismiss() }
            }
            .task {
                async let items: Void = viewModel.loadItems()
                await follow?.load()
                await items
            }
        }
    }
}
