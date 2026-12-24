import Foundation

/// Where each loaded Experience sits on the timeline, with the web's positions and lanes.
public struct TopicExperienceTimeline: Sendable {
    public struct Point: Identifiable, Sendable {
        public let row: TopicExperienceRow
        /// Percent of the width, 5 to 95.
        public let position: Double
        public let lane: Int

        public var id: String {
            row.id
        }
    }

    public let points: [Point]
    public let undated: [TopicExperienceRow]
    public let outcomes: [String?]
    public let laneCount: Int
    public let earliest: TopicExperienceRow?
    /// Nil when every date is the same day.
    public let latest: TopicExperienceRow?

    public init(rows: [TopicExperienceRow]) {
        let dated = rows.enumerated()
            .compactMap { index, row in Self.time(row.occurredOn).map { (row: row, time: $0, index: index) } }
            .sorted { $0.time != $1.time ? $0.time < $1.time : $0.index < $1.index }
        let start = dated.first?.time ?? 0
        let duration = (dated.last?.time ?? 0) - start
        var laneEnds: [Double] = []
        points = dated.map { entry in
            let position = duration > 0 ? 5 + 90 * (entry.time - start) / duration : 50
            let lane = laneEnds.firstIndex { position - $0 >= 10 } ?? laneEnds.count
            if lane == laneEnds.count {
                laneEnds.append(position)
            } else {
                laneEnds[lane] = position
            }
            return Point(row: entry.row, position: position, lane: lane)
        }
        laneCount = laneEnds.count
        earliest = dated.first?.row
        latest = duration > 0 ? dated.last?.row : nil
        undated = rows.filter { $0.occurredOn == nil }
        var seen = Set<String?>()
        outcomes = rows.map(\.outcome).filter { seen.insert($0).inserted }
    }

    private static func time(_ text: String?) -> TimeInterval? {
        let fields = text?.split(separator: "-").compactMap { Int($0) } ?? []
        guard fields.count == 3 else { return nil }
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(secondsFromGMT: 0) ?? .current
        return calendar.date(from: DateComponents(year: fields[0], month: fields[1], day: fields[2]))?
            .timeIntervalSince1970
    }
}
