import SwiftUI
import VouchaLocalization

extension PostCard {
    /// Who wrote the post. An anonymous or deleted post shows neither a name nor an account type.
    @ViewBuilder
    var authorIdentity: some View {
        let isWithheld = post.isAnonymous || post.deletedAt != nil
        if !isWithheld, let authorName {
            Text(UiMessages.string(
                .message(.nativeSwiftRouteSurfaceByUser, textParameters: ["user": authorName]),
                locale: nativeUiLocale
            ))
            .font(Typography.caption)
            .foregroundStyle(Colors.secondaryLabel)
            .lineLimit(1)
        }
        AccountTypeBadge(accountType: isWithheld ? nil : post.createdBy?.accountType)
    }
}
