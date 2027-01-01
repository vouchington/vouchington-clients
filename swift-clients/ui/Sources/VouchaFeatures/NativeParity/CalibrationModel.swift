import Observation
import VouchaAPI
import VouchaCore
import VouchaModels

@Observable
@MainActor
final class CalibrationModel {
    private let client: APIClient
    private let epoch: UInt64
    private var generation = 0
    private(set) var operation: Task<Void, Never>?

    func submit(_ action: CalibrationAction) {
        guard !busy, operation == nil else { return }
        let current = generation
        operation = Task {
            guard current == generation else { return }
            await perform(action)
            if current == generation { operation = nil }
        }
    }

    private(set) var field: CalibrationField = .story
    private(set) var report: CalibrationReport?
    private(set) var busy = false
    private(set) var failure: VouchaError?
    private(set) var applyConflict = false
    private(set) var applied = false
    private(set) var confirmation: Double?

    init(client: APIClient) {
        self.client = client
        epoch = client.sessionEpoch
    }

    func clear() {
        generation += 1
        operation?.cancel()
        operation = nil
        report = nil
        failure = nil
        applyConflict = false
        confirmation = nil
        applied = false
        busy = false
    }

    func select(_ next: CalibrationField) async {
        guard !busy else { return }
        clear()
        field = next
        await perform(.report)
    }

    var suggestion: CalibrationReport.Point? {
        report?.suggestion
    }

    var applicableThreshold: Double? {
        guard let report, report.setId?.isEmpty == false, let point = suggestion,
              point.precision != nil, point.recall != nil, point.threshold != report.current else { return nil }
        return point.threshold
    }

    func requestConfirmation() {
        guard !busy, epoch == client.sessionEpoch else { return }
        confirmation = applicableThreshold
    }

    func cancelConfirmation() {
        confirmation = nil
    }

    private static func isConflict(_ error: VouchaError) -> Bool {
        switch error {
        case .api(409, _), .apiMessage(409, _, _): true
        default: false
        }
    }

    private func canPerform(_ action: CalibrationAction) -> Bool {
        switch action {
        case let .apply(value): confirmation == value && applicableThreshold == value
        case let .label(id, _): report?.rows.contains(where: { $0.id == id && !$0.stale }) == true
        case .sample, .report: true
        }
    }

    func perform(_ action: CalibrationAction) async {
        guard epoch == client.sessionEpoch else {
            clear()
            return
        }
        guard !busy, canPerform(action) else { return }
        confirmation = nil
        failure = nil
        applyConflict = false
        busy = true
        applied = false
        let current = generation
        defer {
            if generation == current { busy = false }
        }
        do {
            try Task.checkCancellation()
            let response: CalibrationReport = try await client.send(
                .calibration(field, action),
                expectedSessionEpoch: epoch
            )
            guard current == generation else { return }
            guard epoch == client.sessionEpoch else {
                clear()
                return
            }
            report = response
            if case let .apply(value) = action { applied = response.current == value }
        } catch {
            guard current == generation else { return }
            let showError = epoch == client.sessionEpoch && !Task.isCancelled
            clear()
            if showError {
                let reason = error as? VouchaError ?? .api(statusCode: 0, preconditionCode: nil)
                failure = reason
                if case .apply = action { applyConflict = Self.isConflict(reason) }
            }
        }
    }
}
