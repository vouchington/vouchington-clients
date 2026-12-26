import SwiftUI
import VouchaAPI

struct LandingPagesNativeSurface: View {
    @State
    private var viewModel: LandingPagesViewModel

    init(client: APIClient?, initialSlug: String?) {
        _viewModel = State(wrappedValue: LandingPagesViewModel(
            client: client,
            initialSlug: initialSlug
        ))
    }

    var body: some View {
        LandingPagesView(viewModel: viewModel)
    }
}
