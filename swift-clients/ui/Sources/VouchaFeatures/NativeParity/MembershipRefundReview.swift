import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

struct MembershipRefundOperation: Decodable, Identifiable, Equatable {
    let id: String
    let requestedAt: Date
    let amount: Money
    let stopped: Bool
    let cancellationPending: Bool
}

private struct RefundableCharges: Decodable {
    let operations: [MembershipRefundOperation]
    let chargesErrorCode: String?
}

@MainActor
final class ConfirmedRefunds {
    var byMember: [String: Set<String>] = [:]
}

@MainActor
@Observable
final class MembershipRefundReview {
    private let client: APIClient
    private let epoch: UInt64
    private let userID: String
    private var active = true
    private let confirmed: ConfirmedRefunds
    private(set) var refusal: String?
    private(set) var operations: [MembershipRefundOperation] = []
    private(set) var message: UiMessageKey?
    private(set) var busy = false
    private(set) var loaded = false
    private(set) var revision = UUID()

    init(client: APIClient, userID: String, confirmed: ConfirmedRefunds? = nil) {
        self.confirmed = confirmed ?? ConfirmedRefunds()
        self.client = client
        self.userID = userID
        epoch = client.sessionEpoch
    }

    var current: Bool {
        active && client.sessionEpoch == epoch
    }

    func invalidate() {
        active = false
        clear()
    }

    private func lostAccess(_ error: Error) -> Bool {
        guard let apiError = error as? VouchaError else { return false }
        switch apiError {
        case .unauthorized, .sessionExpired, .forbidden: return true
        default: return [401, 403].contains(apiError.apiStatusCode ?? 0)
        }
    }

    private func clear() {
        revision = UUID()
        operations = []
        loaded = false
        message = nil
        refusal = nil
    }

    func load() async {
        guard current, !busy, !Task.isCancelled else { return }
        busy = true
        defer { busy = false }
        await refresh()
    }

    private func refresh() async {
        revision = UUID()
        loaded = false
        message = nil
        refusal = nil
        do {
            let response: RefundableCharges = try await client.send(
                .refundableCharges(userID: userID), expectedSessionEpoch: epoch
            )
            guard current, !Task.isCancelled else { return }
            guard Set(response.operations.map(\.id)).count == response.operations.count,
                  response.operations.allSatisfy({ UUID(uuidString: $0.id) != nil }) else {
                message = .extractedAdminMembershipRefundPanelChargesUnavailable
                return
            }
            loaded = true
            operations = response.operations.filter { confirmed.byMember[userID]?.contains($0.id) != true }
            if response.chargesErrorCode != nil {
                message = .extractedAdminMembershipRefundPanelChargesUnavailable
            }
        } catch {
            guard current, !Task.isCancelled else { return }
            if lostAccess(error) {
                clear()
            }
            message = .extractedAdminMembershipRefundPanelChargesUnavailable
        }
    }

    func close(_ operation: MembershipRefundOperation, reason: RefundResolution, revision requested: UUID) async {
        guard current, !busy, revision == requested, operations.contains(operation),
              operation.amount.knownCurrencyMajorUnitDecimal != nil, !Task.isCancelled else { return }
        busy = true
        revision = UUID()
        loaded = false
        refusal = nil
        operations.removeAll { $0.id == operation.id }
        defer { busy = false }
        do {
            try await client.resolveMembershipRefund(
                operationID: operation.id, reason: reason, expectedSessionEpoch: epoch
            )
            guard current else { return }
            confirmed.byMember[userID, default: []].insert(operation.id)
            await refresh()
            if message == nil { message = .sharedMembershipRefundClosed }
        } catch {
            guard current else { return }
            if lostAccess(error) {
                clear()
            }
            message = closureFailure(error)
            if message == .sharedMembershipRefundCloseFailed, !lostAccess(error),
               case let VouchaError.apiMessage(status, code?, explanation) = error,
               (400 ..< 500).contains(status), !code.isEmpty,
               !explanation.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                refusal = explanation
            }
        }
    }

    private func closureFailure(_ error: Error) -> UiMessageKey {
        // The API client normalizes HTTP 404 to notFound before the error code reaches the form.
        if case VouchaError.notFound = error { return .sharedMembershipRefundGone }
        return switch (error as? VouchaError)?.apiCode {
        case "MEMBERSHIP_REFUND_BUSY": .sharedMembershipRefundBusy
        case "MEMBERSHIP_REFUND_STOPPED": .sharedMembershipRefundStopped
        case "MEMBERSHIP_REFUND_CLOSED": .sharedMembershipRefundClosed
        case "MEMBERSHIP_REFUND_COMPLETE", "MEMBERSHIP_REFUND_NOT_FOUND": .sharedMembershipRefundGone
        default: .sharedMembershipRefundCloseFailed
        }
    }
}
