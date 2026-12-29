import Foundation

/// Keep only the last attempt on this screen. A failed request never writes back after a reload.
struct FinancialCreateKey<Body: Equatable> {
    private var pending: (body: Body, key: String)?

    mutating func key(for body: Body) -> String {
        if let pending, pending.body == body { return pending.key }
        let key = UUID().uuidString.lowercased()
        pending = (body, key)
        return key
    }

    mutating func reset() {
        pending = nil
    }
}
