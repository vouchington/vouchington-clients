import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

struct StripeCaseDraft: Equatable {
    var price = ""
    var currency = ""
    var amount = ""
    var start = ""
    var end = ""

    func reversal(_ id: String) -> Endpoint? {
        let parser = DateFormatter()
        parser.locale = Locale(identifier: "en_US_POSIX")
        parser.timeZone = TimeZone(secondsFromGMT: 0)
        parser.dateFormat = "yyyy-MM-dd HH:mm:ss"
        guard let from = parser.date(from: start), parser.string(from: from) == start,
              let until = parser.date(from: end), parser.string(from: until) == end, from < until,
              !price.isEmpty, price.utf8.count <= 255, !price.contains(where: \.isWhitespace),
              currency.utf8.count == 3, currency.utf8.allSatisfy({ $0 < 128 }),
              amount.utf8.allSatisfy({ (48 ... 57).contains($0) }),
              let units = Int64(amount), units > 0,
              let money = try? Money(amount: units, currency: currency.lowercased()) else { return nil }
        return .createStripeReversalCase(
            id, amount: money, price: price, start: from.ISO8601Format(), end: until.ISO8601Format()
        )
    }
}

@Observable
@MainActor
final class StripeReviewsViewModel {
    enum Decision {
        case dismiss, create
        var label: UiMessageKey {
            self == .dismiss ? .sharedMembershipStripeReviewDismiss : .sharedMembershipStripeReviewCreate
        }
    }

    private let client: APIClient
    private let epoch: UInt64
    private var active = true
    private var resolved: Set<String> = []
    private(set) var rows: [StripePurchaseReview] = []
    private(set) var after: String?
    private(set) var detail: StripePurchaseReview?
    private(set) var busy = false
    private(set) var notice: UiMessageKey?
    private(set) var decision: Decision?
    var draft = StripeCaseDraft() {
        didSet { if oldValue != draft { decision = nil } }
    }

    init(client: APIClient) {
        self.client = client
        epoch = client.sessionEpoch
    }

    private var current: Bool {
        active && client.sessionEpoch == epoch
    }

    func invalidate() {
        active = false
        rows = []
        detail = nil
        draft = StripeCaseDraft()
        decision = nil
        notice = nil
        after = nil
    }

    func load(more: Bool = false) async {
        guard current, !busy, detail == nil, !more || after != nil else { return }
        busy = true
        notice = nil
        defer { busy = false }
        let cursor = more ? after : nil
        do {
            let page: Page<StripePurchaseReview> = try await client.send(
                .stripeReviews(after: cursor), expectedSessionEpoch: epoch
            )
            guard current else { return }
            guard page.results.allSatisfy({ valid($0) }) else {
                notice = .nativeSwiftModerationReportsActionFailed
                return
            }
            if !more { rows = [] }
            var seen = resolved.union(rows.map(\.id))
            rows += page.results.filter { seen.insert($0.id).inserted }
            after = page.pageInfo.hasNextPage && page.pageInfo.endCursor != cursor ? page.pageInfo.endCursor : nil
        } catch {
            if current { notice = .nativeSwiftModerationReportsActionFailed }
        }
    }

    private func valid(_ row: StripePurchaseReview) -> Bool {
        UUID(uuidString: row.id) != nil && !row.originatingInvoiceId.isEmpty &&
            ["family", "direct"].contains(row.winningSourceKind) && ["pro", "plus"].contains(row.winningPlan)
    }

    func select(_ review: StripePurchaseReview) async {
        guard current, !busy, detail == nil, rows.contains(review) else { return }
        busy = true
        notice = nil
        defer { busy = false }
        do {
            let selected: StripePurchaseReview = try await client.send(
                .stripeReview(review.id),
                expectedSessionEpoch: epoch
            )
            guard current else { return }
            guard selected.id == review.id, valid(selected) else {
                notice = .nativeSwiftModerationReportsActionFailed
                return
            }
            detail = selected
        } catch VouchaError.notFound {
            if current { removeUnavailable(review.id) }
        } catch {
            if current { notice = .nativeSwiftModerationReportsActionFailed }
        }
    }

    private func removeUnavailable(_ id: String) {
        rows.removeAll { $0.id == id }
        notice = .sharedMembershipStripeReviewUnavailable
    }

    func prepare(_ choice: Decision) {
        guard current, let detail, !busy, decision == nil else { return }
        guard choice == .dismiss || draft.reversal(detail.id) != nil else {
            notice = .sharedMembershipStripeReviewInvalid
            return
        }
        notice = nil
        decision = choice
    }

    func cancel() {
        guard !busy else { return }
        notice = nil
        if decision != nil {
            decision = nil
        } else {
            detail = nil
            draft = StripeCaseDraft()
        }
    }

    func confirm() async {
        guard current, !busy, let selected = detail, let choice = decision else { return }
        let endpoint: Endpoint
        switch choice {
        case .dismiss: endpoint = .dismissStripeReview(selected.id)
        case .create:
            guard let request = draft.reversal(selected.id) else { return }
            endpoint = request
        }
        busy = true
        decision = nil
        defer { busy = false }
        do {
            let receipt: StripeReviewReceipt = try await client.send(endpoint, expectedSessionEpoch: epoch)
            guard current else { return }
            guard receipt.disposed, receipt.reversalCaseCreated == (choice == .create) else {
                notice = .sharedMembershipStripeReviewUnknown
                detail = nil
                draft = StripeCaseDraft()
                return
            }
            resolved.insert(selected.id)
            rows.removeAll { $0.id == selected.id }
            notice = choice == .create ? .sharedMembershipStripeReviewCaseCreated :
                .sharedMembershipStripeReviewDismissed
        } catch {
            guard current else { return }
            if case .notFound = error as? VouchaError {
                removeUnavailable(selected.id)
            } else {
                notice = choice == .create ? reversalFailure(error) : .sharedMembershipStripeReviewUnknown
                if notice == .sharedMembershipStripeReviewInvalid { return }
            }
        }
        detail = nil
        draft = StripeCaseDraft()
    }
}

private func reversalFailure(_ error: Error) -> UiMessageKey {
    switch error as? VouchaError {
    case .api(400, "INVALID_INPUT"), .apiMessage(400, "INVALID_INPUT", _): .sharedMembershipStripeReviewInvalid
    case .api(409, "CONFLICT"), .apiMessage(409, "CONFLICT", _): .sharedMembershipStripeReviewDuplicate
    default: .sharedMembershipStripeReviewUnknown
    }
}
