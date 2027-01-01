import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct PostDelivery: Identifiable {
    enum DeliveryKey: Hashable {
        case direct(String)
        case share(postId: String, deliveryId: String)
    }

    var id: DeliveryKey {
        if let shareId { return .share(postId: post.id, deliveryId: shareId) }
        return .direct(post.id)
    }

    let shareId: String?
    var post: Post
    let share: FeedShare?
}

struct FeedShare {
    let senderId: String
    let username: String
    let note: String?

    init?(deliveryType: String?, sharedById: String?, users: [String: PublicUser]?, note: String?) {
        guard deliveryType == nil || deliveryType == "share",
              let sharedById, let user = users?[sharedById], user.id == sharedById,
              let username = user.username, AccountNamePresentation.name(username) != nil else { return nil }
        senderId = sharedById
        self.username = username
        self.note = deliveryType == "share" && note?.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty == false
            ? note : nil
    }
}

struct FeedShareByline: View {
    @Environment(\.locale)
    private var locale
    let share: FeedShare
    let deliveryId: String?
    let viewerId: String?
    let reports: DeliveryNoteReports

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.xs) {
            Text(UiMessages.string(
                .message(.nativeSwiftRouteSurfaceSharedByUser, textParameters: ["user": .userContent(share.username)]),
                locale: locale
            ))
            .font(Typography.caption)
            .foregroundStyle(Colors.secondaryLabel)
            if let note = share.note {
                Text(verbatim: note)
                if let deliveryId, let viewerId, !viewerId.isEmpty, viewerId != share.senderId {
                    DeliveryNoteReportButton(
                        note: .init(deliveryId: deliveryId, senderId: share.senderId, text: note),
                        reports: reports
                    )
                }
            }
        }
        .listRowSeparator(.hidden)
    }
}
