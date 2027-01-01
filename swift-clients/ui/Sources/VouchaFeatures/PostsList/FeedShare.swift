import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct PostDelivery: Identifiable, Sendable {
    struct DeliveryKey: Hashable {
        let postId: String
        let shareId: String?
    }

    let id: DeliveryKey
    var post: Post
    let share: FeedShare?
}

struct FeedShare: Sendable {
    let username: String
    let note: String?

    init?(deliveryType: String?, sharedById: String?, users: [String: PublicUser]?, note: String?) {
        guard deliveryType == nil || deliveryType == "share",
              let sharedById, let user = users?[sharedById], user.id == sharedById,
              let username = user.username, AccountNamePresentation.name(username) != nil else { return nil }
        self.username = username
        self.note = deliveryType == "share" && note?.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty == false
            ? note : nil
    }
}

struct FeedShareByline: View {
    @Environment(\.locale)
    private var locale
    let share: FeedShare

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
            }
        }
        .listRowSeparator(.hidden)
    }
}
