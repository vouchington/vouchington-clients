import VouchaModels

struct RssFeedListRow: Identifiable {
    let deliveryId: String
    let item: RssFeedItem
    let showsStory: Bool
    var share: FeedShare?

    var id: String {
        deliveryId
    }
}
