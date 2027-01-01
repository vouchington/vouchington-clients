public enum CalibrationField: String, Sendable, CaseIterable {
    case story = "story_distance"
    case topic = "topic_distance"
    case spam = "spam_similarity"
    case ban = "ban_evasion_similarity"
    case search = "search_distance"
}

public enum CalibrationLabel: String, Codable, Sendable, CaseIterable {
    case same, different, skip
}

public struct CalibrationReport: Codable, Sendable {
    public struct Pair: Codable, Sendable, Identifiable {
        public let id: String
        @RequiredNullable public var label: CalibrationLabel?
        @RequiredNullable public var hint: Bool?
        public let leftText: String
        public let rightText: String
        public let rank: Int
        public let distance: Double
        public let stale: Bool
    }

    public struct Bounds: Codable, Sendable {
        public let low: Double
        public let high: Double
    }

    public struct Rate: Codable, Sendable {
        public let rate: Double
        public let confidence95: Bounds
    }

    public struct Point: Codable, Sendable {
        public let threshold: Double
        public let predicted: Int
        public let correct: Int
        public let relevant: Int
        public let missedLimit: Int
        public let missedThreshold: Int
        @RequiredNullable public var precision: Rate?
        @RequiredNullable public var recall: Rate?
        public let f1Score: Double
        @RequiredNullable public var cleared: Double?
    }

    @RequiredNullable public var setId: String?
    public let current: Double
    public let floor: Double
    public let rows: [Pair]
    public let rateScope: String
    public let size: Int
    @RequiredNullable public var limit: Int?
    @RequiredNullable public var topK: Double?
    @RequiredNullable public var suggestion: Point?
    public let points: [Point]
}

extension CalibrationReport.Point {
    private enum CodingKeys: String, CodingKey {
        case threshold, predicted, correct, relevant, missedLimit, missedThreshold, precision, recall, cleared
        case f1Score = "f1"
    }
}
