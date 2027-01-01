import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaModels

enum StaffReportSource: Equatable {
    case notes(userId: String)
    case copyright
}

/// Deliberately project the staff responses without collecting claimant contact or evidence fields.
struct StaffReportRow: Identifiable {
    let id: String
    let name: String?
    let username: String?
    let deleted: Bool?
    let date: Date
    let community: String?
    let body: String?
    var noticeId: String?
    var imageId: String?
}

private struct StaffNotes: Decodable {
    struct Note: Decodable {
        let id: String
        let targetUserId: String
        let authorUsername: String?
        let authorDisplayName: String?
        @RequiredNullable
        var authorIsDeleted: Bool?
        let createdAt: Date
        let communityName: String?
        let body: String
        @RequiredNullable
        var deletedAt: Date?
    }

    let notes: [Note]
    let pageInfo: Page<Note>.PageInfo
}

private struct StaffCopyright: Decodable {
    struct Notice: Decodable {
        let id: String
        let staydownMatches: [Match]
        let staydownMatchesHasMore: Bool
    }

    struct Match: Decodable {
        let imageId: String
        let id: String
        let uploadedByUsername: String?
        @RequiredNullable
        var uploadedByIsDeleted: Bool?
        let matchedAt: Date
    }

    let copyrightNotices: [Notice]
    let pageInfo: Page<Notice>.PageInfo
}

@MainActor
@Observable
final class StaffReportRecords: Identifiable {
    let source: StaffReportSource
    private let client: APIClient
    private let epoch: UInt64
    private var seenCursors: Set<String> = []
    private(set) var page = CursorPaginationState<StaffReportRow>()
    private(set) var truncated = false
    private var denied = false
    @ObservationIgnored
    var observation: SessionInvalidationObservation?

    init(source: StaffReportSource, client: APIClient, epoch: UInt64) {
        self.source = source
        self.client = client
        self.epoch = epoch
    }

    var canRead: Bool {
        !denied && client.sessionEpoch == epoch
    }

    func invalidate() {
        observation = nil
        denied = true
        page.reset()
        truncated = false
    }

    func load() async {
        guard canRead, let request = page.beginNextPage() else { return }
        do {
            let result = try await fetch(after: request.cursor)
            guard page.isCurrent(request) else { return }
            guard canRead else { return invalidate() }
            try Task.checkCancellation()
            if result.more {
                guard let next = result.cursor, next.trimmedOrNil != nil,
                      seenCursors.insert(next).inserted else { throw VouchaError.unexpected("cursor") }
            }
            truncated = truncated || result.truncated
            page.complete(request, items: result.rows, endCursor: result.cursor, hasNextPage: result.more)
        } catch {
            guard page.isCurrent(request) else { return }
            if !canRead || Self.accessLost(error) {
                invalidate()
            } else if Task.isCancelled || error is CancellationError {
                page.cancel(request)
            } else {
                page.fail(request, error: .unexpected("staff-records"))
            }
        }
    }

    private static func accessLost(_ error: Error) -> Bool {
        switch error as? VouchaError {
        case .unauthorized, .sessionExpired, .forbidden: true
        case let .api(status, _), let .apiMessage(status, _, _): status == 401 || status == 403
        default: false
        }
    }

    private struct RecordsPage {
        let rows: [StaffReportRow]
        let cursor: String?
        let more: Bool
        let truncated: Bool
    }

    private func fetch(after: String?) async throws -> RecordsPage {
        switch source {
        case let .notes(userId):
            let result: StaffNotes = try await client.send(
                .userModerationNotes(userId: userId, after: after, limit: 20), expectedSessionEpoch: epoch
            )
            guard result.notes.allSatisfy({ $0.targetUserId == userId }) else {
                throw VouchaError.unexpected("target")
            }
            let rows = result.notes.filter { $0.deletedAt == nil }.map {
                StaffReportRow(
                    id: $0.id, name: $0.authorDisplayName, username: $0.authorUsername,
                    deleted: $0.authorIsDeleted, date: $0.createdAt, community: $0.communityName, body: $0.body
                )
            }
            return RecordsPage(
                rows: rows, cursor: result.notes.last?.id, more: result.pageInfo.hasNextPage, truncated: false
            )
        case .copyright:
            let result: StaffCopyright = try await client.send(
                .copyrightStaffReviewQueue(after: after, limit: 20), expectedSessionEpoch: epoch
            )
            let rows = result.copyrightNotices.flatMap { notice in
                notice.staydownMatches.map { match in
                    StaffReportRow(
                        id: match.id, name: nil, username: match.uploadedByUsername,
                        deleted: match.uploadedByIsDeleted, date: match.matchedAt, community: nil, body: nil,
                        noticeId: notice.id, imageId: match.imageId
                    )
                }
            }
            return RecordsPage(
                rows: rows, cursor: result.pageInfo.endCursor, more: result.pageInfo.hasNextPage,
                truncated: result.copyrightNotices.contains(where: \.staydownMatchesHasMore)
            )
        }
    }
}

struct StaffReportReadBinding {
    let accountId: String?
    let scope: (epoch: UInt64, credentialOwnership: UInt64)
}

extension ModerationReportsViewModel {
    func showRecords(_ source: StaffReportSource) {
        guard viewerTier.isStaff, let client, let binding = recordsBinding,
              let recordsEpoch = client.readEpoch(accountId: binding.accountId, scope: binding.scope) else { return }
        let records = StaffReportRecords(source: source, client: client, epoch: recordsEpoch)
        records.observation = client.observeSessionEpochChanges { [weak self, weak records] in
            guard let records else { return }
            records.invalidate()
            if self?.presentedRecords === records { self?.presentedRecords = nil }
        }
        guard records.canRead else { return }
        presentedRecords = records
    }
}
