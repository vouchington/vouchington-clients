import Foundation

/// Keep the last unacknowledged send per thread for the lifetime of the composer.
@MainActor
final class ReplyAttempts {
    private struct Attempt {
        let text: String
        let key = UUID().uuidString
    }

    private var epoch: UInt64?
    private var attempts: [String: Attempt] = [:]

    func key(for conversationId: String, text: String, sessionEpoch: UInt64) -> String {
        if epoch != sessionEpoch {
            attempts.removeAll()
            epoch = sessionEpoch
        }
        if let attempt = attempts[conversationId], attempt.text.utf8.elementsEqual(text.utf8) {
            return attempt.key
        }
        let attempt = Attempt(text: text)
        attempts[conversationId] = attempt
        return attempt.key
    }

    func confirm(_ key: String, for conversationId: String) {
        if attempts[conversationId]?.key == key {
            attempts[conversationId] = nil
        }
    }
}
