import Foundation
import VouchaModels

extension NativeChatMCPFact {
    static func make(
        tool name: String, option: DecodedJSONValue?, arguments: DecodedJSONValue? = nil,
        content: DecodedJSONValue
    ) -> Self? {
        switch (name, option) {
        case ("read_my_preferences", .string("email")): makeEmailPreferences(content)
        case ("read_my_preferences", .string("general")): makeGeneralPreferences(content)
        case ("read_my_profile", .string("bio")): makeProfileBio(content)
        case ("read_my_profile", .string("links")): makeProfileLinks(content)
        case ("read_feed", .string("posts")): makeFeedPostIds(content)
        case ("read_feed", .string("rss_items")): makeFeedRssItemIds(content)
        case ("read_feed", .string("referral_links")): makeFeedReferralLinks(content)
        case ("read_reference_data", .string("countries")): makeReference(content, countries: true)
        case ("read_reference_data", .string("currencies")): makeReference(content, countries: false)
        default: makeContent(tool: name, option: option, arguments: arguments, content: content)
        }
    }

    private static func makeContent(
        tool name: String, option: DecodedJSONValue?, arguments: DecodedJSONValue?, content: DecodedJSONValue
    ) -> Self? {
        switch (name, option) {
        case ("read_reference_data", .string("platform_stats")): NativeChatCounts.platform(content)
        case ("read_community", .string("list_item_counts")): NativeChatCounts.community(content)
        case ("read_posts", .string("search")): makePostSearch(content)
        case ("read_posts", .string("details")): makePostDetails(content)
        case ("read_rss_feed_item", .string("list")): makeRssItemList(content)
        case ("read_rss_feed_item", .string("details")): makeRssItemDetails(content)
        case ("get_domain_ratings", nil): makeDomain(content)
        case ("get_story", nil): makeStoryItems(content)
        default: makeAccount(tool: name, option: option, arguments: arguments, content: content)
        }
    }

    private static func makeNotificationCount(_ content: DecodedJSONValue) -> Self? {
        struct Outcome: Decodable {
            let success: Bool
            let markedRead: Int32
            let hasMore: Bool
        }
        guard let result = decodeContent(Outcome.self, content), result.success, result.markedRead >= 0 else {
            return nil
        }
        return .notificationsMarked(count: Int(result.markedRead), queued: result.hasMore)
    }

    private static func makeAccount(
        tool name: String, option: DecodedJSONValue?, arguments: DecodedJSONValue?, content: DecodedJSONValue
    ) -> Self? {
        switch (name, option) {
        case ("read_my_notifications", .string("unread")): unread(content)
        case ("mark_notifications_read", .string("all")): makeNotificationCount(content)
        case ("mark_notifications_read", .string("one")), ("delete_notification", nil):
            singleNotification(name, arguments, content)
        case ("get_my_financial_profile", nil): makeFinancialProfile(content)
        case ("manage_bookmark", .string("set")): makeBookmarkSet(arguments: arguments, content: content)
        case ("manage_bookmark", .string("remove")): makeBookmarkRemove(arguments: arguments, content: content)
        case ("search_copyright_notices_for_association", nil): makeCopyrightNotices(content)
        case ("list_repeat_infringer_accounts", nil): makeRepeatInfringers(content)
        default: nil
        }
    }

    private static func singleNotification(
        _ name: String, _ arguments: DecodedJSONValue?, _ content: DecodedJSONValue
    ) -> Self? {
        guard case let .object(input)? = arguments, input.count == 1,
              case let .string(id)? = input["notification_id"], UUID(uuidString: id) != nil,
              case let .object(result) = content, result.count == 1,
              case .bool(true)? = result["success"] else { return nil }
        return name == "delete_notification" ? .notificationDeletionQueued : .notificationRead
    }
}
