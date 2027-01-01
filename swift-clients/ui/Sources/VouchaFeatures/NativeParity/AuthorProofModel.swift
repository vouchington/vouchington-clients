import Foundation
import Observation
import VouchaAPI
import VouchaLocalization
import VouchaModels

extension NativeCommentThreadViewModel {
    fileprivate func applyProofVerification(_ verified: Bool) {
        proofRevision += 1
        rootPost?.proofVerified = verified
    }

    var authorProofPostId: String? {
        guard isSignedIn, sessionIsActive, let currentUserId, !currentUserId.isEmpty,
              let client, client.sessionEpoch == threadEpoch, let post = rootPost,
              communityReviewState?.isReadOnly != true,
              post.postType != .comment, post.postType != .topicRecommendation,
              post.deletedAt == nil, post.createdById == currentUserId,
              UUID(uuidString: post.id) != nil else { return nil }
        return post.id
    }
}

@Observable
@MainActor
final class AuthorProofModel {
    private let thread: NativeCommentThreadViewModel
    private let postId: String
    private var revision = 0
    private(set) var status: AuthorProofStatus?
    private(set) var message: UiVerbatimText?
    private(set) var loadFailed = false
    private(set) var busy = false
    private(set) var selection: AuthorProofFile?
    var confirmingRemoval = false
    var choosingFile = false

    init(thread: NativeCommentThreadViewModel, postId: String) {
        self.thread = thread
        self.postId = postId
    }

    private var current: Bool {
        thread.authorProofPostId == postId && !Task.isCancelled
    }

    func clear() {
        revision += 1
        selection = nil
        message = nil
        confirmingRemoval = false
        choosingFile = false
        busy = false
        status = nil
        loadFailed = false
    }

    func load() async {
        guard current, !busy else { return }
        busy = true
        await refresh(revision)
    }

    private func refresh(_ operation: Int) async {
        guard let client = thread.client, let epoch = thread.threadEpoch else { return }
        status = nil
        loadFailed = false
        let response: AuthorProofStatus? = try? await client.send(
            .authorProof(postId: postId), expectedSessionEpoch: epoch
        )
        guard revision == operation else { return }
        busy = false
        guard current else { return }
        status = response
        if let response {
            thread.applyProofVerification(response.hasProof && response.proofVerified)
        }
        loadFailed = response == nil
    }

    func chooseFile() {
        selection = nil
        message = nil
        choosingFile = true
    }

    func select(_ url: URL) async {
        guard current, !busy, status?.hasProof == false else { return }
        selection = nil
        message = nil
        busy = true
        let operation = revision
        let file = await Task.detached(priority: .userInitiated) { try? Self.read(url) }.value
        guard revision == operation else { return }
        busy = false
        guard current else { return }
        selection = file
        if file == nil { message = .message(.sharedProofInvalidFile) }
    }

    private nonisolated static func read(_ url: URL) throws -> AuthorProofFile? {
        guard url.isFileURL else { return nil }
        let scoped = url.startAccessingSecurityScopedResource()
        defer { if scoped { url.stopAccessingSecurityScopedResource() } }
        let attributes = try url.resourceValues(forKeys: [.isRegularFileKey, .fileSizeKey])
        guard attributes.isRegularFile == true, let size = attributes.fileSize,
              size > 0, size <= AuthorProofFile.maximumBytes else { return nil }
        let handle = try FileHandle(forReadingFrom: url)
        defer { try? handle.close() }
        guard let bytes = try handle.read(upToCount: size + 1), bytes.count == size else { return nil }
        return AuthorProofFile(bytes)
    }

    func upload() async {
        guard let selection, status?.hasProof == false else { return }
        await update(.upload(selection), success: .sharedProofUploaded)
    }

    func remove() async {
        guard let status, status.hasProof, !status.legalHold else { return }
        await update(.remove, success: .sharedProofRemoved)
    }

    private func update(_ change: AuthorProofChange, success: UiMessageKey) async {
        guard current, !busy, let client = thread.client, let epoch = thread.threadEpoch else { return }
        let operation = revision
        busy = true
        selection = nil
        message = nil
        do {
            try await client.updateAuthorProof(postId: postId, change: change, expectedEpoch: epoch)
            guard current, revision == operation else { return }
            // No previous verification applies after the attachment is changed.
            thread.applyProofVerification(false)
            message = .message(success)
            await thread.refreshAfterEdit(client: client, edit: thread.editSequence, loads: thread.loadSequence)
        } catch {
            guard current, revision == operation else { return }
            message = (error as? AuthorProofRefusal).map { .verbatim($0.message) }
                ?? .message(.sharedProofUpdateFailed)
        }
        guard current, revision == operation else { return }
        await refresh(operation)
    }
}
