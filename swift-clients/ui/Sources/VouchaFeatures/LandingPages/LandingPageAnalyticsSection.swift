import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization

struct LandingPageAnalyticsSection: View {
    @Environment(\.locale)
    var nativeUiLocale
    @Bindable
    var viewModel: LandingPagesViewModel

    var body: some View {
        Section(header: Text(verbatim: UiMessages.string(.nativeSwiftLandingPagesAnalytics, locale: nativeUiLocale))) {
            if viewModel.isAnalyticsPaidAccessRequired {
                LandingPageAnalyticsUpgradeNotice()
            } else {
                switch viewModel.selectedPageAnalyticsState {
                case .idle, .loading:
                    HStack(spacing: Spacing.sm) {
                        ProgressView()
                        Text(UiMessages.string(.nativeSwiftLandingPagesLoadingAnalytics, locale: nativeUiLocale))
                    }
                case let .error(error):
                    VStack(alignment: .leading, spacing: Spacing.sm) {
                        Text(verbatim: error.errorDescription ?? UiMessages.string(
                            .nativeSwiftLandingPagesAnalyticsUnavailable,
                            locale: nativeUiLocale
                        ))
                        .foregroundStyle(Colors.negativeVote)
                        Button(UiMessages.string(.nativeSwiftCommonTryAgain, locale: nativeUiLocale)) {
                            Task { await viewModel.reloadSelectedPageAnalytics() }
                        }
                    }
                case .loaded:
                    if viewModel.selectedPageAnalytics?.isPending == true {
                        computingState
                    } else if let analytics = viewModel.selectedPageAnalytics {
                        LazyVStack(alignment: .leading, spacing: Spacing.sm) {
                            analyticsRow(
                                icon: "chart.line.uptrend.xyaxis",
                                title: .nativeSwiftRouteSurfaceVisits,
                                detail: .count(analytics.totalVisits, item: "visit")
                            )
                            analyticsRow(
                                icon: "cursorarrow.click",
                                title: .nativeSwiftRouteSurfaceClicks,
                                detail: .count(analytics.totalClicks, item: "click")
                            )
                            analyticsRow(
                                icon: "person.2",
                                title: .nativeSwiftRouteSurfaceUniqueVisitors,
                                detail: .count(analytics.uniqueVisitors, item: "visitor")
                            )
                        }
                    } else {
                        Text(UiMessages.string(.nativeSwiftLandingPagesAnalyticsUnavailable, locale: nativeUiLocale))
                            .foregroundStyle(Colors.secondaryLabel)
                    }
                }
            }
        }
    }

    @ViewBuilder
    private var computingState: some View {
        if viewModel.isAnalyticsStillComputing {
            VStack(alignment: .leading, spacing: Spacing.sm) {
                Text(UiMessages.string(.nativeLandingPagesAnalyticsStillComputing, locale: nativeUiLocale))
                    .foregroundStyle(Colors.secondaryLabel)
                Button(UiMessages.string(.nativeSwiftCommonTryAgain, locale: nativeUiLocale)) {
                    Task { await viewModel.reloadSelectedPageAnalytics() }
                }
            }
        } else {
            HStack(spacing: Spacing.sm) {
                ProgressView()
                Text(UiMessages.string(.sharedLandingPageAnalyticsComputing, locale: nativeUiLocale))
            }
        }
    }

    private func analyticsRow(icon: String, title: UiMessageKey, detail: UiVerbatimText) -> some View {
        NativeSurfaceRow(row: .init(icon: icon, title: .message(title), detail: detail))
    }
}

struct LandingPageAnalyticsUpgradeNotice: View {
    @Environment(\.locale)
    var nativeUiLocale

    var body: some View {
        Text(UiMessages.string(.nativeSwiftLandingPagesAnalyticsPaidAccessRequired, locale: nativeUiLocale))
            .foregroundStyle(Colors.secondaryLabel)
        NavigationLink(UiMessages.string(.nativeSwiftTagManagementViewPlans, locale: nativeUiLocale), value: "/plans")
    }
}
