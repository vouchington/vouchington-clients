public enum PostContentPresentation: Equatable, Sendable {
    case content
    case removedForAuthor
    case underReviewForStaff
    case unavailable
}

public extension Post {
    var isCommentPlaceholder: Bool {
        placeholderState != nil
    }

    /// Clearance is a coarse display state. Public eligibility also depends on server-owned context.
    func contentPresentation(viewerId: String?, isStaffViewer: Bool = false) -> PostContentPresentation {
        guard !isCommentPlaceholder else { return .unavailable }
        guard clearanceStatus == .rejected else { return .content }
        if let viewerId, !viewerId.isEmpty, viewerId == createdById { return .removedForAuthor }
        if isStaffViewer { return .underReviewForStaff }
        return .unavailable
    }

    /// Inline placements were authorized by the server; staff review uses its separate reveal gate.
    func canShowInlineImages(isStaffViewer: Bool) -> Bool {
        !isCommentPlaceholder && deletedAt == nil && clearanceStatus != .rejected &&
            !(isStaffViewer && clearanceStatus == .inReview)
    }

    /// Web keeps media visible to staff even when the staff member is also the author.
    func canShowAuthoredMedia(isStaffViewer: Bool = false) -> Bool {
        !isCommentPlaceholder && (clearanceStatus != .rejected || isStaffViewer)
    }
}
