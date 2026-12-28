import Foundation
@testable import VouchaModels

extension ImportResult {
    static func fixture(
        id: String? = nil, input: String, status: ImportResultStatus,
        error: String? = nil, entityId: String? = nil,
        errorCode: RssFeedImportErrorCode? = nil, topicSlug: String? = nil
    ) -> Self {
        .init(
            id: id, input: input, status: status, error: error, entityId: entityId,
            recommendationPostId: nil, errorCode: errorCode, topicSlug: topicSlug
        )
    }
}

extension RssFeedImportSummary {
    static func fixture(
        id: String, totalRows: Int, completedRows: Int, skippedRows: Int = 0,
        failedRows: Int, pendingRows: Int, completedAt: Date?, createdAt: Date
    ) -> Self {
        .init(
            id: id, totalRows: totalRows, skippedRows: skippedRows, completedRows: completedRows,
            failedRows: failedRows, pendingRows: pendingRows, completedAt: completedAt, createdAt: createdAt
        )
    }
}
