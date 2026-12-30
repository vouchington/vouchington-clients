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
@Observable
final class MembershipRefundReview {
    private let client: APIClient
    private let epoch: UInt64
    private let userID: String
    private var active = true
    private var confirmed: Set<String> = []
    private(set) var operations: [MembershipRefundOperation] = []
    private(set) var message: UiMessageKey?
    private(set) var busy = false
    private(set) var loaded = false
    private(set) var revision = UUID()

    init(client: APIClient, userID: String) {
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
            operations = response.operations.filter { !confirmed.contains($0.id) }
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
        operations.removeAll { $0.id == operation.id }
        defer { busy = false }
        do {
            try await client.resolveMembershipRefund(
                operationID: operation.id, reason: reason, expectedSessionEpoch: epoch
            )
            guard current else { return }
            confirmed.insert(operation.id)
            await refresh()
            if message == nil { message = .sharedMembershipRefundClosed }
        } catch {
            guard current else { return }
            if lostAccess(error) {
                clear()
            }
            message = closureFailure(error)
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
