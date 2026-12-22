import Foundation

public struct ExperienceDetails: Codable, Sendable {
    public let attempt: String?
    public let result: String?
    public let outcomeText: String?
    public let applicationDate: String?
    public let occurredPrecision: String?
    public let creditScoreRange: String?
}

extension Post {
    public var experienceSummary: String? {
        guard postType == .experience, deletedAt == nil, placeholderState == nil else { return nil }
        let date = structuredData?.applicationDate.map {
            structuredData?.occurredPrecision == "month" ? String($0.prefix(7)) : $0
        }
        let labels = [experienceTemplateKey, structuredData?.attempt, structuredData?.result]
            .compactMap { $0?.replacingOccurrences(of: "_", with: " ") }
        let values = labels + [structuredData?.outcomeText, date, structuredData?.creditScoreRange].compactMap { $0 }
        return values.isEmpty ? nil : values.joined(separator: " · ")
    }
}
