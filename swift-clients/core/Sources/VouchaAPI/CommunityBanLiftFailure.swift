import Foundation

public struct CommunityBanLiftFailure: Error, Sendable {
    public let statusCode: Int
    public let cap: Int?
}
