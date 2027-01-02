import VouchaModels

extension NativeChatMCPFact {
    static func unread(_ content: DecodedJSONValue) -> NativeChatMCPFact? {
        guard let result = NativeChatMCPFact.decodeContent(UnreadCount.self, content),
              result.success, result.unreadCount >= 0 else { return nil }
        return .unreadNotifications(count: result.unreadCount, capped: result.unreadCountCapped)
    }
}

private struct UnreadCount: Decodable {
    let success: Bool
    let unreadCount: Int32
    let unreadCountCapped: Bool
}
