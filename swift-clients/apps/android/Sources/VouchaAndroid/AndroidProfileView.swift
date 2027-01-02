import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaLocalization

struct AndroidProfileView: View {
    private enum Action { case load, choose, save }

    @State
    private var model: AndroidAvatarModel
    @State
    private var action: Action? = .load
    @Environment(\.locale)
    private var locale
    @State
    private var membership: AndroidMembershipModel
    @State
    private var membershipRefresh = 0
    @State
    private var restoreTask: Task<Void, Never>?
    private let config: AppConfig

    init(
        client: APIClient, config: AppConfig, userID: String, epoch: UInt64,
        currentUserID: @escaping @MainActor () -> String?
    ) {
        _membership = State(initialValue: AndroidMembershipModel(
            client: client, userID: userID, epoch: epoch, currentUserID: currentUserID
        ))
        self.config = config
        _model = State(initialValue: AndroidAvatarModel(client: client, userID: userID, epoch: epoch))
    }

    var body: some View {
        Form {
            Group {
                if let user = model.user {
                    if let username = user.username { Text(verbatim: username) }
                    avatar
                    if model.selection != nil {
                        Button(message(.nativeSwiftCommonSave)) { action = .save }
                        Button(message(.nativeSwiftCommonCancel)) { model.discard() }
                    }
                    Button(message(user.profileImageId == nil && model.selection == nil
                            ? .nativeSwiftProfileUploadPhoto : .nativeSwiftProfileReplacePhoto)) {
                        action = .choose
                    }
                } else if model.message != nil {
                    Button(message(.nativeCommonRetry)) { action = .load }
                }
                if model.busy { ProgressView() }
                if let key = model.message { Text(message(key)) }
            }
            .disabled(action != nil || model.busy)
            AndroidMembershipSection(model: membership, retry: { membershipRefresh += 1 }, restore: restore)
        }
        .task(id: membershipRefresh) {
            await membership.load()
            await membership.loadCatalog()
        }
        .task(id: action) {
            switch action {
            case .load: await model.load()
            case .choose: await model.choose()
            case .save: await model.save()
            case nil: return
            }
            if !Task.isCancelled { action = nil }
        }
        .onDisappear {
            restoreTask?.cancel()
            restoreTask = nil
            membership.reset()
            model.reset()
            action = .load
        }
    }

    private func restore() {
        guard restoreTask == nil else { return }
        restoreTask = Task {
            await membership.restore()
            if !Task.isCancelled { restoreTask = nil }
        }
    }

    @ViewBuilder
    private var avatar: some View {
        if let selection = model.selection {
            if let data = selection.preview, let image = thumbnail(data) {
                image.resizable().scaledToFit().frame(width: 128, height: 128)
                    .accessibilityLabel(avatarLabel)
            } else {
                Text(message(.nativeSwiftMarkdownEditorPreviewUnavailable))
            }
        } else if let url = model.avatarURL(config: config) {
            AsyncImage(url: url) { phase in
                if let image = phase.image {
                    image.resizable().scaledToFit().frame(width: 128, height: 128)
                        .accessibilityLabel(avatarLabel)
                } else if phase.error != nil {
                    Text(message(.nativeSwiftMarkdownEditorPreviewUnavailable))
                } else {
                    ProgressView()
                }
            }
            .id(url)
        }
    }

    private var avatarLabel: Text {
        Text(message(.nativeSwiftRouteMetadataMainProfileSettingsProfileImageTitle))
    }

    private func thumbnail(_ data: Data) -> Image? {
        #if os(Android) || canImport(UIKit)
            guard let image = UIImage(data: data) else { return nil }
            return Image(uiImage: image)
        #else
            guard let image = NSImage(data: data) else { return nil }
            return Image(nsImage: image)
        #endif
    }

    private func message(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: locale)
    }
}
