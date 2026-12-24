import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// The series controls under an experience: each one appears only when the server offers it.
struct ExperienceSeriesPanel: View {
    @Environment(\.locale)
    private var nativeUiLocale
    let post: Post
    let client: APIClient?
    let currentUserId: String?
    let onNavigate: (String) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            if post.offersExperienceFollowUp {
                Button(UiMessages.string(.sharedExperienceSeriesAddFollowUp, locale: nativeUiLocale)) {
                    onNavigate("/experiences/create?follow_up_to=\(post.id)")
                }
                .buttonStyle(.bordered)
                .accessibilityIdentifier("experience-add-follow-up")
            }
            if post.canFollowExperienceSeries == true, let client, let currentUserId {
                ExperienceSeriesFollowButton(client: client, postId: post.id)
                    .id("\(post.id)|\(currentUserId)")
            }
            if let neighbors = post.experienceSeriesNeighbors {
                ExperienceSeriesLinks(
                    label: .sharedExperienceSeriesPrevious, members: neighbors.previous, onNavigate: onNavigate
                )
                ExperienceSeriesLinks(
                    label: .sharedExperienceSeriesNext, members: neighbors.next, onNavigate: onNavigate
                )
            }
        }
    }
}

private struct ExperienceSeriesFollowButton: View {
    @Environment(\.locale)
    private var nativeUiLocale
    @State
    private var model: ExperienceSeriesFollowModel

    init(client: APIClient, postId: String) {
        _model = State(initialValue: ExperienceSeriesFollowModel(client: client, postId: postId))
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.xs) {
            Button(UiMessages.string(
                model.isFollowing ? .nativeSwiftDesignSystemFollowing : .nativeSwiftDesignSystemFollow,
                locale: nativeUiLocale
            )) {
                Task { await model.toggle() }
            }
            .buttonStyle(.bordered)
            .disabled(!model.isReady || model.isPending)
            .accessibilityAddTraits(model.isFollowing ? .isSelected : [])
            .accessibilityIdentifier("experience-series-follow")
            if let message = model.errorMessage {
                Text(UiMessages.string(message, locale: nativeUiLocale))
                    .font(Typography.caption)
                    .foregroundStyle(Colors.negativeVote)
            }
        }
        .task { await model.load() }
    }
}
