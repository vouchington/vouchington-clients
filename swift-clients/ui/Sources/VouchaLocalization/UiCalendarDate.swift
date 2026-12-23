import Foundation

/// A day or a month with no time zone, such as `2026-02`. It is formatted in the zone it was read in,
/// so the device's zone cannot move it to another day or month.
public struct UiCalendarDate: Equatable, Sendable {
    private let value: Date
    private let hasDay: Bool

    /// Reads `yyyy-MM` or `yyyy-MM-dd`. Returns nil for anything else, including a date that does not exist.
    public init?(_ text: String, monthOnly: Bool) {
        let fields = text.split(separator: "-", omittingEmptySubsequences: false)
        let numbers = fields.compactMap { Int($0) }
        guard fields.map(\.count) == [4, 2] || fields.map(\.count) == [4, 2, 2],
              numbers.count == fields.count else { return nil }
        let requested = DateComponents(year: numbers[0], month: numbers[1], day: numbers.count == 3 ? numbers[2] : 1)
        let calendar = Self.calendar
        guard let value = calendar.date(from: requested),
              calendar.dateComponents([.year, .month, .day], from: value) == requested else { return nil }
        self.value = value
        hasDay = numbers.count == 3 && !monthOnly
    }

    func formatted(locale: UiLocale) -> String {
        let formatter = DateFormatter()
        formatter.locale = locale.foundationLocale
        formatter.calendar = Self.calendar
        formatter.timeZone = Self.calendar.timeZone
        formatter.setLocalizedDateFormatFromTemplate(hasDay ? "yMMMMd" : "yMMMM")
        return formatter.string(from: value)
    }

    private static var calendar: Calendar {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(secondsFromGMT: 0) ?? .current
        return calendar
    }
}
