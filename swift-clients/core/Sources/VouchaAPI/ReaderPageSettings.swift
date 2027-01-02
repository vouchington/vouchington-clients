import VouchaModels

/// Use the same per-field bounds and fallbacks as the reader-config producer.
public struct ReaderPageSettings: Sendable {
    public let emptyPageLimit: Int
    private let compact: Int
    private let inline: Int

    public init(_ reader: ReaderLimits? = nil) {
        func valid(_ value: Int?, maximum: Int, fallback: Int) -> Int {
            guard let value, (1 ... maximum).contains(value) else { return fallback }
            return value
        }
        emptyPageLimit = valid(reader?.emptyPageLimit, maximum: 10, fallback: 5)
        compact = valid(reader?.compactPageSize, maximum: 100, fallback: 25)
        inline = valid(reader?.inlinePageSize, maximum: 25, fallback: 10)
    }

    public func pageSize(inline: Bool) -> Int {
        inline ? self.inline : compact
    }
}

public extension APIClient {
    func readerPageSettings() async -> ReaderPageSettings {
        let limits: ContentLimitsResponse? = try? await send(.contentLimits())
        return ReaderPageSettings(limits?.reader)
    }
}
