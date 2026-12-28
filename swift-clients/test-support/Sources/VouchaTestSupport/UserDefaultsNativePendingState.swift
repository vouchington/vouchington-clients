import Foundation

public struct UserDefaultsNativePendingState: @unchecked Sendable {
    private let key: String
    private let defaults: UserDefaults

    public init(key: String, defaults: UserDefaults) {
        self.key = key
        self.defaults = defaults
    }

    public func read() -> Data? {
        defaults.data(forKey: key)
    }

    public func write(_ data: Data) -> Bool {
        defaults.set(data, forKey: key)
        return true
    }

    public func delete() throws {
        defaults.removeObject(forKey: key)
    }
}
