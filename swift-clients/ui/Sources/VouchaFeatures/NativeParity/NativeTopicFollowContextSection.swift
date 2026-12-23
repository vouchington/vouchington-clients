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
                voteGroups
                followers
                footer
            }
        }
        .padding(.horizontal, Spacing.md)
        .task(id: "\(topicId)|\(viewerId ?? "")") {
            await viewModel.load(topicId: topicId, viewerId: viewerId)
        }
    }

    private var header: some View {
        Text(localized(.extractedTopicsTopicFollowContextFromPeopleYouFollowB18bce42))
            .font(Typography.subheadline)
            .fontWeight(.semibold)
    }

    @ViewBuilder
    private var voteGroups: some View {
        if let positive = viewModel.state.positive {
            voteGroup(
                positive,
                title: .extractedTopicsTopicFollowContextPositiveSignalsForThisTopicA4338781,
                empty: .extractedTopicsTopicFollowContextNoFollowedUsersLeftApositiveSignalForThis48c0c962
            )
        }
        if let negative = viewModel.state.negative {
            voteGroup(
                negative,
                title: .extractedTopicsTopicFollowContextNegativeSignalsForThisTopicD8ffd099,
                empty: .extractedTopicsTopicFollowContextNoFollowedUsersLeftAnegativeSignalForThisD22b1c9b
            )
        }
    }

    private func voteGroup(_ group: UserTrustContextGroup, title: UiMessageKey, empty: UiMessageKey) -> some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            groupHeading(title, count: UiMessages.number(group.total, locale: nativeUiLocale))
            userRows(group.users, identifier: "topic-vote-row")
            if group.users.isEmpty {
                secondary(localized(empty))
            }
            overflow(group.overflow)
        }
    }

    @ViewBuilder
    private var followers: some View {
        if viewModel.state.hasPage {
            groupHeading(
                .extractedTopicsTopicFollowContextFollowThisTopic5b12931d,
                count: viewModel.state.totalIsExact || viewModel.state.shownCount > 0 ? countText : nil
            )
            userRows(viewModel.state.users, identifier: "topic-follower-row")
            if viewModel.state.users.isEmpty {
                secondary(localized(
                    viewModel.state.totalIsExact
                        ? .extractedTopicsTopicFollowContextNoFollowedUsersFollowThisTopic25a8aed7
                        : .extractedTopicsTopicFollowerSectionNoMatchesYet
                ))
            }
            overflow(viewModel.state.followerOverflow)
        }
    }

    private func groupHeading(_ title: UiMessageKey, count: String?) -> some View {
        HStack {
            Text(localized(title))
                .font(Typography.subheadline)
            Spacer(minLength: Spacing.sm)
            if let count {
                secondary(count)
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

    private func userRows(_ users: [PublicUser], identifier: String) -> some View {
        ForEach(users) { user in
            Button { onNavigate?(NativeUserProfileNavigationTarget.user(user)) } label: {
                UserRow(user: user, avatarURL: imageConfig.imageURL(for: user.profileImagePlacement, width: 96))
            }
            .buttonStyle(.plain)
            .accessibilityIdentifier(identifier)
        }
    }

    @ViewBuilder
    private func overflow(_ count: Int) -> some View {
        if count > 0 {
            secondary(UiMessages.string(
                .extractedSocialFollowContextCardAndOverflowMore221c6bd9,
                parameters: ["overflow": UiMessages.number(count, locale: nativeUiLocale)],
                locale: nativeUiLocale
            ))
        }
    }

    private func secondary(_ text: String) -> some View {
        Text(verbatim: text)
            .foregroundStyle(.secondary)
    }

    @ViewBuilder
    private var footer: some View {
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
