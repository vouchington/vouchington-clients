import Foundation
import VouchaModels

/// Dedicated moderation-context detail. Private signals are null for non-staff callers.
struct UserModerationContext: Codable {
    let accountAgeMs: Double
    @RequiredNullable
    var trustTier: Int?
    @RequiredNullable
    var activeSuspension: UserModerationSuspension?
    @RequiredNullable
    var contentRemovalCount: Int?
    @RequiredNullable
    var contentRemovalCountCapped: Bool?
    @RequiredNullable
    var communityRemovalCount: Int?
}

struct UserModerationSuspension: Codable {
    let suspendedAt: Date
    @RequiredNullable
    var suspendedReason: String?
}

/// Notes are access-filtered by the server for the requesting moderator.
struct UserModNote: Codable {
    let id: String
    let createdAt: Date
    let targetUserId: String
    let authorUserId: String
    @RequiredNullable
    var authorUsername: String?
    let authorIsDeleted: Bool
    @RequiredNullable
    var authorDisplayName: String?
    @RequiredNullable
    var communityId: String?
    @RequiredNullable
    var communityName: String?
    let body: String
    @RequiredNullable
    var deletedAt: Date?
}

struct UserModerationContextPageInfo: Codable {
    let hasNextPage: Bool
}

struct UserModerationContextResponse: Codable {
    let context: UserModerationContext
    let notes: [UserModNote]
    let pageInfo: UserModerationContextPageInfo
}
