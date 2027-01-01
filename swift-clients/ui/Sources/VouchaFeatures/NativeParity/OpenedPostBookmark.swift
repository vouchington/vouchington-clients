import Foundation
import SwiftUI
import VouchaAPI
import VouchaAuth
import VouchaCore
import VouchaLocalization

public struct PostReadViewer: Equatable, Sendable {
    let id: String
    let epoch: UInt64

    @MainActor
    public init?(session: SessionManager) {
        guard !session.isSuspended, let id = session.currentUserId, let epoch = session.publishedSessionEpoch else {
            return nil
        }
        self.init(id: id, epoch: epoch)
    }

    init(id: String, epoch: UInt64) {
        self.id = id
        self.epoch = epoch
    }
}

public extension EnvironmentValues {
    @Entry var postReadViewer: PostReadViewer?
}

struct PostReadBookmark {
    struct Target: Equatable {
        let viewer: PostReadViewer
        let postId: String
    }

    var target: Target?
    var read = false
    var manuallyUnread = false
    var pending = false
    var failure: UiMessageKey?
}

extension NativeCommentThreadViewModel {
    func readTarget(_ viewer: PostReadViewer?) -> PostReadBookmark.Target? {
        guard let viewer, !viewer.id.isEmpty, isSignedIn, sessionIsActive, currentUserId == viewer.id,
              viewer.epoch == threadEpoch, client?.sessionEpoch == viewer.epoch,
              communityReviewState == nil, let post = rootPost, post.deletedAt == nil, post.placeholderState == nil,
              post.postType != .comment, UUID(uuidString: post.id) != nil else { return nil }
        return .init(viewer: viewer, postId: post.id)
    }

    func opened(_ target: PostReadBookmark.Target) async {
        guard readTarget(target.viewer) == target, readBookmark.target != target else { return }
        // Preserve a manual unread decision across reloads and modal dismissals on this detail.
        let read = bookmarksByPostId[target.postId]?["read"] == true
        readBookmark = PostReadBookmark(target: target, read: read)
        if !read { await setPostRead(true, target: target) }
    }

    func setPostRead(_ read: Bool, target: PostReadBookmark.Target) async {
        guard let client, readTarget(target.viewer) == target, readBookmark.target == target,
              !readBookmark.pending, readBookmark.read != read else { return }
        readBookmark.pending = true
        readBookmark.failure = nil
        defer {
            if readBookmark.target == target { readBookmark.pending = false }
        }
        let endpoint = read ? Endpoint.markPostRead(postId: target.postId) : .markPostUnread(postId: target.postId)
        do {
            let _: EmptyResponse = try await client.send(
                endpoint.withHeaders(["X-Expected-Viewer-Id": target.viewer.id]),
                expectedSessionEpoch: target.viewer.epoch
            )
            guard readBookmark.target == target, readTarget(target.viewer) == target else { return }
            readBookmark.read = read
            readBookmark.manuallyUnread = !read
        } catch {
            guard readBookmark.target == target, readTarget(target.viewer) == target else { return }
            let api = error as? VouchaError
            if api?.apiStatusCode == 429 {
                readBookmark.failure = .sharedRateLimitRetryLater
            } else if api?.apiStatusCode == 403, api?.isStaffMfaRequired == true {
                readBookmark.failure = .sharedStaffMfaBannerBody
            } else {
                readBookmark.failure = .nativeCommonSomethingWentWrong
            }
        }
    }
}

struct OpenedPostBookmark: View {
    let viewer: PostReadViewer?
    @Environment(\.locale)
    var locale
    let thread: NativeCommentThreadViewModel

    var body: some View {
        if let target = thread.readTarget(viewer) {
            VStack(alignment: .leading) {
                if thread.readBookmark.target == target {
                    if thread.readBookmark.read {
                        Button(UiMessages.string(.sharedReadBookmarkMarkUnread, locale: locale)) {
                            Task { await thread.setPostRead(false, target: target) }
                        }
                        .disabled(thread.readBookmark.pending)
                    }
                    if let failure = thread.readBookmark.failure {
                        Text(UiMessages.string(failure, locale: locale))
                    }
                }
            }
            .task(id: target) { await thread.opened(target) }
        }
    }
}

struct PostUnreadFocus: ViewModifier {
    let manuallyUnread: Bool
    @AccessibilityFocusState
    private var focused: Bool

    func body(content: Content) -> some View {
        content.accessibilityFocused($focused)
            .onChange(of: manuallyUnread) { _, unread in
                if unread { focused = true }
            }
    }
}
