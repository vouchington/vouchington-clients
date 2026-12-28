import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

@Observable @MainActor
final class AndroidAvatarModel {
    typealias Upload = @Sendable (Data, String) async throws -> ImageUploadState

    private struct Identity: Decodable {
        let identity: PrivateUser
    }

    private let client: APIClient
    private let userID: String
    private let epoch: UInt64
    private let upload: Upload
    private var generation = 0
    private(set) var user: PrivateUser?
    private(set) var selection: AndroidAvatarSelection?
    private(set) var message: UiMessageKey?
    private(set) var busy = false

    init(client: APIClient, userID: String, epoch: UInt64, upload: Upload? = nil) {
        self.client = client
        self.userID = userID
        self.epoch = epoch
        self.upload = upload ?? { data, type in
            try await ImageUploadService(client: client, expectedSessionEpoch: epoch)
                .uploadImage(data: data, contentType: type)
        }
    }

    func avatarURL(config: AppConfig) -> URL? {
        guard let placement = user?.profileImagePlacement,
              let value = config.imageURL(
                  forPlacementId: placement.placementId,
                  revision: placement.placementRevision,
                  imageId: placement.imageId,
                  width: 144
              ) else { return nil }
        return URL(string: value)
    }

    func load() async {
        guard user == nil else { return }
        await perform(failure: .nativeSwiftEmptyStateUnableToLoad) { token in
            try await self.refresh(.myIdentity, token: token)
        }
    }

    func choose(using picker: () async throws -> AndroidAvatarSelection? = AndroidAvatarSelection.pick) async {
        guard user != nil else { return }
        await perform(failure: .nativeCommonSomethingWentWrong) { token in
            if let selected = try await picker(), self.current(token) {
                self.selection = selected
            }
        }
    }

    func discard() {
        guard !busy else { return }
        selection = nil
        message = nil
    }

    func reset() {
        generation += 1
        busy = false
        user = nil
        discard()
    }

    func save() async {
        guard let selection else { return }
        await perform(failure: .nativeSwiftImageSelectionUploadFailed) { token in
            let state = try await self.upload(selection.bytes, selection.contentType)
            guard self.current(token) else { return }
            if state.blocked { throw AndroidAvatarError.blocked }
            guard !state.id.isEmpty, state.ready || state.uploadStatus == .complete else {
                throw AndroidAvatarError.invalid
            }
            try await self.refresh(.updateIdentity(profileImageId: .value(state.id)), token: token)
            guard self.current(token) else { return }
            self.selection = nil
            self.message = .nativeSwiftCommonSaved
        }
    }

    private func refresh(_ endpoint: Endpoint, token: Int) async throws {
        let response: Identity = try await client.send(endpoint, expectedSessionEpoch: epoch)
        guard current(token) else { return }
        guard response.identity.id == userID else { throw AndroidAvatarError.invalid }
        user = response.identity
    }

    private func current(_ token: Int) -> Bool {
        generation == token && !Task.isCancelled && client.sessionEpoch == epoch
    }

    private func perform(failure: UiMessageKey, _ action: (Int) async throws -> Void) async {
        let token = generation
        guard !busy, current(token) else { return }
        busy = true
        message = nil
        defer {
            if generation == token {
                if current(token) { busy = false } else { reset() }
            }
        }
        do {
            try await action(token)
        } catch {
            guard current(token) else { return }
            switch error {
            case AndroidAvatarError.blocked:
                selection = nil
                message = .nativeSwiftImageSelectionBlocked
            case AndroidAvatarError.tooLarge: message = .nativeSwiftImageSelectionImageTooLarge
            default: message = failure
            }
        }
    }
}
