import SwiftUI
import UniformTypeIdentifiers
import VouchaAPI
import VouchaAuth
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct NativePostComposeSurface: View {
    @Environment(\.locale)
    var nativeUiLocale
    @State
    private var composeViewModel: NativePostComposeViewModel
    @State
    private var showingTurnstile = false
    @State
    var showingImageImporter = false
    private let client: APIClient?
    private let turnstileSiteKey: String?

    init(
        client: APIClient?,
        communityIdOrSlug: String? = nil,
        initialPostType: PostType = .discussion,
        isAdministrator: Bool = false,
        turnstileSiteKey: String? = nil,
        followUp: ExperienceFollowUp? = nil,
        currentUserId: String? = nil
    ) {
        self.client = client
        self.turnstileSiteKey = turnstileSiteKey
        _composeViewModel = State(
            initialValue: NativePostComposeViewModel(
                client: client,
                communityIdOrSlug: communityIdOrSlug,
                initialPostType: initialPostType,
                isAdministrator: isAdministrator,
                followUp: followUp,
                currentUserId: currentUserId
            )
        )
    }

    var plansDestination: NativeRouteDestinationView {
        NativeRouteDestinationView(entry: NativeParityCatalog.entry(for: .plans), client: client)
    }

    func turnstileChallenge(viewModel: NativePostComposeViewModel) -> NativeTurnstileChallengeView {
        NativeTurnstileChallengeView(
            siteKey: turnstileSiteKey ?? AppConfig.shared.requiredTurnstileSiteKey,
            action: viewModel.communityIdOrSlug == nil ? .postsCreate : .communitiesCreatePost,
            baseURL: client?.baseURL ?? AppConfig.shared.baseURL
        ) { token in
            viewModel.turnstileToken = token
            showingTurnstile = false
        }
    }

    var body: some View {
        @Bindable
        var viewModel = composeViewModel

        VStack(alignment: .leading, spacing: Spacing.md) {
            followUpHeading(viewModel: viewModel)
            Picker(
                UiMessages.string(.nativeSwiftPresentationType, locale: nativeUiLocale),
                selection: $viewModel.postType
            ) {
                ForEach(viewModel.availablePostTypes, id: \.self) { type in
                    Text(UiMessages.string(type.titleKey, locale: nativeUiLocale))
                        .tag(type)
                }
            }
            .pickerStyle(.segmented)

            TextField(UiMessages.string(.nativeSwiftLandingPagesTitle, locale: nativeUiLocale), text: $viewModel.title)
                .textFieldStyle(.roundedBorder)

            NativeMarkdownEditor(client: client, markdown: $viewModel.bodyText)

            if viewModel.postType == .link {
                TextField(
                    UiMessages.string(.nativeSwiftLandingPagesLinkUrl, locale: nativeUiLocale),
                    text: $viewModel.linkURL
                )
                .textFieldStyle(.roundedBorder)
            }

            if viewModel.postType == .discussion {
                discussionCategorySection(viewModel: viewModel)
            }

            imageSection(viewModel: viewModel)
            NativePostTypeSpecificFields(viewModel: viewModel)

            turnstileVerification(viewModel: viewModel)

            composeActions(viewModel: viewModel)
            composeStatus(viewModel: viewModel)
            drafts(viewModel: viewModel)
        }
        .sheet(isPresented: $showingTurnstile) {
            turnstileChallenge(viewModel: viewModel)
        }
        .sheet(isPresented: $viewModel.showingPlans) {
            NavigationStack {
                plansDestination
                    .toolbar {
                        ToolbarItem(placement: .cancellationAction) {
                            Button(UiMessages.string(.nativeSwiftCommonDone, locale: nativeUiLocale)) {
                                viewModel.showingPlans = false
                            }
                        }
                    }
            }
        }
        .fileImporter(
            isPresented: $showingImageImporter,
            allowedContentTypes: [.image],
            allowsMultipleSelection: true
        ) { result in
            if case let .success(urls) = result {
                viewModel.startImageUploadBatch(from: urls)
            }
        }
        .emailVerificationRecovery(
            client: client,
            gate: viewModel.emailVerificationGate
        )
        .task { await viewModel.loadImageLimit() }
        .onDisappear { viewModel.clearImagePreviewsForNavigation() }
    }

    private func turnstileVerification(viewModel: NativePostComposeViewModel) -> some View {
        Button {
            showingTurnstile = true
        } label: {
            Label(
                UiMessages.string(
                    viewModel.turnstileToken == nil ? .nativeSwiftCommonVerify : .nativeAuthVerified,
                    locale: nativeUiLocale
                ),
                systemImage: viewModel.turnstileToken == nil ? "checkmark.shield" : "checkmark.shield.fill"
            )
        }
        .buttonStyle(.bordered)
    }

}

extension NativePostComposeSurface {
    @ViewBuilder
    func composeStatus(viewModel: NativePostComposeViewModel) -> some View {
        if let warning = viewModel.markdownWarning {
            Text(UiMessages.string(warning, locale: nativeUiLocale)).foregroundStyle(Colors.negativeVote)
        }
        if case let .error(error) = viewModel.state,
           let message = ImagePlacementErrorPresentation.message(for: error)
           ?? NativePostLimitErrorPresentation.message(for: error) {
            Text(UiMessages.string(message, locale: nativeUiLocale))
                .foregroundStyle(Colors.negativeVote)
        }

        if case .error = viewModel.state, let limit = viewModel.postingLimit {
            Text(limit.message(locale: nativeUiLocale))
            if limit.canUpgrade {
                Button(UiMessages.string(.nativeSwiftTagManagementViewPlans, locale: nativeUiLocale)) {
                    viewModel.showingPlans = true
                }
            }
        } else if case let .error(.api(_, code)) = viewModel.state,
                  let key = NativeContributionAdmissionPresentation.messageKey(code) {
            Text(UiMessages.string(key, locale: nativeUiLocale))
                .font(Typography.subheadline)
                .foregroundStyle(Colors.secondaryLabel)
                .accessibilityAddTraits(.isStaticText)
        }

        if case .required = viewModel.state {
            Text(UiMessages.string(.nativeSwiftPostComposeVerificationTokenRequired, locale: nativeUiLocale))
                .font(Typography.subheadline)
                .foregroundStyle(Colors.secondaryLabel)
        }

        ForEach(viewModel.profileFailures, id: \.self) { failure in
            Text(UiMessages.string(failure, locale: nativeUiLocale)).foregroundStyle(Colors.negativeVote)
        }
        if let publishedPostId = viewModel.publishedPostId {
            Text(UiMessages.string(
                .nativeSwiftPostComposePublishedPost,
                parameters: ["id": UiMessages.string(.verbatim(publishedPostId), locale: nativeUiLocale)],
                locale: nativeUiLocale
            ))
            .font(Typography.subheadline)
            .foregroundStyle(Colors.secondaryLabel)
        }
    }
}
