public struct EngineeringPartitionStatusResponse: Codable, Sendable {
    public let tables: [EngineeringPartitionTable]
}

public struct EngineeringPartitionTable: Codable, Identifiable, Sendable, Hashable {
    public var estimatedRows: Int?
    public var highWaterRows: Int?
    public var minimumSplitRows: Int?
    public var firstSplitPending: Bool?
    public var splitRefusal: String?
    public var splitOperator: String?
    public let name: String
    public let partitionCount: Int
    public let totalSizeBytes: Int
    public let partitions: [EngineeringPartitionInfo]

    public func encode(to encoder: any Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(name, forKey: .name)
        try container.encode(partitionCount, forKey: .partitionCount)
        try container.encode(totalSizeBytes, forKey: .totalSizeBytes)
        try container.encode(partitions, forKey: .partitions)
        try container.encode(estimatedRows, forKey: .estimatedRows)
        try container.encode(highWaterRows, forKey: .highWaterRows)
        try container.encode(minimumSplitRows, forKey: .minimumSplitRows)
        try container.encodeIfPresent(firstSplitPending, forKey: .firstSplitPending)
        try container.encodeIfPresent(splitRefusal, forKey: .splitRefusal)
        try container.encode(splitOperator, forKey: .splitOperator)
    }

    public var id: String {
        name
    }
}

public struct EngineeringPartitionInfo: Codable, Identifiable, Sendable, Hashable {
    public var bound: String?
    public let name: String
    public let sizeBytes: Int
    /// Why the producer will not drop this partition; absent when it is eligible.
    public let dropRefusal: String?

    public var id: String {
        name
    }
}
