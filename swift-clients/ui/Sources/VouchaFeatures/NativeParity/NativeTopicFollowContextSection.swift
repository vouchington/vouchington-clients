import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct NativeTopicFollowContextSection: View {
    @Environment(\.locale)
    var nativeUiLocale
    let topicId: String
    let viewerId: String?
    let imageConfig: AppConfig
    var onNavigate: ((String) -> Void)?
    @State
    var viewModel: NativeTopicFollowContextViewModel

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            if viewModel.state.isVisible {
                header
                people
                footer
            }
        }
        .padding(.horizontal, Spacing.md)
        .task(id: "\(topicId)|\(viewerId ?? "")") {
            await viewModel.load(topicId: topicId, viewerId: viewerId)
        }
    }

    private var header: some View {
        HStack {
            Text(localized(.extractedTopicsTopicFollowContextFromPeopleYouFollowB18bce42))
                .font(Typography.subheadline)
                .fontWeight(.semibold)
            Spacer(minLength: Spacing.sm)
            if viewModel.state.hasPage, viewModel.state.shownCount > 0 {
                Text(verbatim: countText)
                    .foregroundStyle(.secondary)
            }
        }
    }

    private var countText: String {
        let count = UiMessages.number(viewModel.state.shownCount, locale: nativeUiLocale)
        guard !viewModel.state.totalIsExact else { return count }
        return UiMessages.string(
            .extractedTopicsTopicFollowerSectionLowerBoundCount,
            parameters: ["count": count],
            locale: nativeUiLocale
        )
    }

    @ViewBuilder private var people: some View {
        ForEach(viewModel.state.users) { user in
            Button { onNavigate?(NativeUserProfileNavigationTarget.user(user)) } label: {
                UserRow(user: user, avatarURL: imageConfig.imageURL(for: user.profileImagePlacement, width: 96))
            }
            .buttonStyle(.plain)
            .accessibilityIdentifier("topic-follower-row")
        }
        if viewModel.state.hasPage, viewModel.state.users.isEmpty {
            Text(localized(.extractedTopicsTopicFollowerSectionNoMatchesYet))
                .foregroundStyle(.secondary)
        }
    }

    @ViewBuilder private var footer: some View {
        if viewModel.state.hasFailed {
            Text(localized(.extractedTopicsTopicFollowerSectionLoadFailed))
                .foregroundStyle(.secondary)
        }
        if viewModel.state.hasFailed || viewModel.state.canKeepLooking {
            Button(localized(
                viewModel.state.hasFailed ? .nativeCommonRetry : .extractedTopicsTopicFollowerSectionKeepLooking
            )) {
                Task { await viewModel.keepLooking() }
            }
            .buttonStyle(.bordered)
            .disabled(viewModel.state.isLoading)
        }
    }

    private func localized(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: nativeUiLocale)
    }
}
