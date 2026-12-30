import Foundation
import VouchaModels

struct UserModerationNote: Codable, Identifiable {
    let id: String
    let targetUserId: String
    let authorUserId: String?
    @RequiredNullable
    var authorUsername: String?
    @RequiredNullable
    var authorIsDeleted: Bool?
    @RequiredNullable
    var authorDisplayName: String?
    let communityId: String?
    @RequiredNullable
    var communityName: String?
    let body: String
    let createdAt: Date
    @RequiredNullable
    var deletedAt: Date?
}

struct UserModerationNotesResponse: Codable {
    let notes: [UserModerationNote]
    let pageInfo: Page<UserModerationNote>.PageInfo
}

struct UserModerationNoteResponse: Codable {
    let note: UserModerationNote
}
