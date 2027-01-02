import Foundation

public struct ExperienceDetails: Codable, Sendable {
    public let attempt: String?
    public let result: String?
    public let outcomeText: String?
    public let applicationDate: String?
    public let occurredPrecision: String?
    public let creditScoreRange: String?

    /// Staff verification binds the complete response, including template fields outside the summary.
    public let receivedFields: DecodedJSONObject

    private enum CodingKeys: String, CodingKey {
        case attempt, result, outcomeText, applicationDate, occurredPrecision, creditScoreRange
    }

    public init(from decoder: Decoder) throws {
        let fields = try decoder.container(keyedBy: CodingKeys.self)
        attempt = try fields.decodeIfPresent(String.self, forKey: .attempt)
        result = try fields.decodeIfPresent(String.self, forKey: .result)
        outcomeText = try fields.decodeIfPresent(String.self, forKey: .outcomeText)
        applicationDate = try fields.decodeIfPresent(String.self, forKey: .applicationDate)
        occurredPrecision = try fields.decodeIfPresent(String.self, forKey: .occurredPrecision)
        creditScoreRange = try fields.decodeIfPresent(String.self, forKey: .creditScoreRange)
        receivedFields = try DecodedJSONObject(from: decoder)
    }
}
