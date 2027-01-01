import Observation
import VouchaAPI

private struct UnreadResponse: Decodable {
    let unreadCount: Int
    let unreadCountCapped: Bool
    let unreadCountObservedAtUs: Int64
    let pollIntervalSeconds: Int?
}

/// Successful read mutations can return an empty body or no usable observation.
private struct NotificationReceipt: Decodable {
    let observation: UnreadResponse?

    init(from decoder: Decoder) throws {
        observation = try? UnreadResponse(from: decoder)
    }
}

@Observable
@MainActor
final class NotificationBadge {
    struct Count {
        let value: Int
        let capped: Bool
    }

    private(set) var count: Count?
    private var observedAt: Int64 = 0
    private var epoch: UInt64?

    @discardableResult
    func receive(_ endpoint: Endpoint, client: APIClient) async throws -> Int? {
        let current = client.sessionEpoch
        resetIfNeeded(current)
        let receipt: NotificationReceipt = try await client.send(endpoint)
        try Task.checkCancellation()
        guard current == client.sessionEpoch else { throw CancellationError() }
        guard let result = receipt.observation else { return nil }
        if result.unreadCountObservedAtUs > observedAt, result.unreadCount >= 0 {
            observedAt = result.unreadCountObservedAtUs
            count = result.unreadCount > 0
                ? Count(value: result.unreadCount, capped: result.unreadCountCapped)
                : nil
        }
        return result.pollIntervalSeconds
    }

    private func resetIfNeeded(_ current: UInt64) {
        if current != epoch {
            count = nil
            observedAt = 0
            epoch = current
        }
    }

    func poll(
        client: APIClient,
        sleep: (Duration) async throws -> Void = { try await Task.sleep(for: $0) }
    ) async {
        var interval = 60
        while !Task.isCancelled {
            if let seconds = try? await receive(.unreadNotifications, client: client) {
                interval = min(3_600, max(30, seconds))
            }
            resetIfNeeded(client.sessionEpoch)
            do {
                try await sleep(.seconds(interval))
            } catch {
                return
            }
        }
    }
}
