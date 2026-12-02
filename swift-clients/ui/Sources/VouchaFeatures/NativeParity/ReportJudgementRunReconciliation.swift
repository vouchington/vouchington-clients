import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

enum ReportJudgementRunEnded: Error, Equatable {
    case failed, expired

    var messageKey: UiMessageKey {
        switch self {
        case .failed: .nativeSwiftModerationReportsAiJudgementRunFailed
        case .expired: .nativeSwiftModerationReportsAiJudgementRunExpired
        }
    }
}

enum ReportJudgementRunReconciliation {
    static func read(
        reportId: String,
        runId: String,
        maximumReads: Int,
        delay: @Sendable () async throws -> Void,
        read: (String, String) async throws -> ModerationReportJudgementRunResponse
    ) async throws {
        guard maximumReads > 0, !reportId.isEmpty, !runId.isEmpty else { return }
        for attempt in 0 ..< maximumReads {
            if Task.isCancelled { return }
            let run: ModerationReportJudgementRunResponse
            do {
                run = try await read(reportId, runId)
            } catch {
                if isCancellation(error) { return }
                throw error
            }
            if try Task.isCancelled || isFinished(run.status) { return }
            if attempt + 1 < maximumReads {
                do {
                    try await delay()
                } catch {
                    if isCancellation(error) { return }
                    throw error
                }
            }
        }
    }

    private static func isFinished(_ status: ModerationAIRunStatus) throws -> Bool {
        switch status {
        case .failed: throw ReportJudgementRunEnded.failed
        case .expired: throw ReportJudgementRunEnded.expired
        case .succeeded: true
        case .active: false
        }
    }

    private static func isCancellation(_ error: Error) -> Bool {
        switch error {
        case is CancellationError:
            true
        case VouchaError.cancelled:
            true
        case let VouchaError.network(urlError) where urlError.code == .cancelled:
            true
        default:
            false
        }
    }
}

public extension ModerationReportsViewModel {
    internal func invalidateReportReads() {
        generation += 1
    }

    func isJudgementPending(_ reportId: String) -> Bool {
        judgementAdmissions.admission(reportId, owner: judgementOwner) != nil
    }

    func hasAdmittedJudgementRun(_ reportId: String) -> Bool {
        judgementAdmissions.admission(reportId, owner: judgementOwner)?.runId != nil
    }

    func refreshPendingJudgement(_ reportId: String) async {
        guard viewerTier.isStaff, let client, let report = report(id: reportId),
              let admission = judgementAdmissions.admission(reportId, owner: judgementOwner),
              let runId = admission.runId, !isQueueActionInProgress
        else { return }
        isMutatingQueue = true
        defer { isMutatingQueue = false }
        actionErrors[reportId] = nil
        do {
            try await readAdmittedJudgement(
                report,
                runId: runId,
                token: admission.token,
                revision: generation,
                client: client
            )
        } catch {
            actionErrors[reportId] = message(for: error)
        }
    }

    internal func reconcileAdmittedReportJudgement(
        _ report: StaffModerationReport,
        client: APIClient
    ) async throws {
        guard let reserved = judgementAdmissions.admit(report.id, owner: judgementOwner) else { return }
        let revision = generation
        let admission: ModerationReportJudgementResponse
        do {
            admission = try await client.send(.rerunModerationReportJudgement(reportId: report.id))
        } catch {
            let rejected: Bool = switch error {
            case VouchaError.unauthorized, VouchaError.forbidden, VouchaError.notFound:
                true
            case let VouchaError.api(statusCode, _), let VouchaError.apiMessage(statusCode, _, _):
                (400 ..< 500).contains(statusCode) && statusCode != 408
            default:
                false
            }
            if rejected {
                judgementAdmissions.remove(report.id, owner: judgementOwner, token: reserved.token)
            }
            throw error
        }
        guard admission.queued else {
            judgementAdmissions.remove(report.id, owner: judgementOwner, token: reserved.token)
            return
        }
        guard !admission.runId.isEmpty else { return }
        judgementAdmissions.record(admission.runId, reportId: report.id, owner: judgementOwner, token: reserved.token)
        try await readAdmittedJudgement(
            report,
            runId: admission.runId,
            token: reserved.token,
            revision: revision,
            client: client
        )
    }

    private func readAdmittedJudgement(
        _ report: StaffModerationReport, runId: String, token: UUID, revision: Int, client: APIClient
    ) async throws {
        func isCurrent() -> Bool {
            !Task.isCancelled && revision == generation && self.report(id: report.id) != nil
                && judgementAdmissions.admission(report.id, owner: judgementOwner)?.token == token
        }
        try await ReportJudgementRunReconciliation.read(
            reportId: report.id, runId: runId, maximumReads: judgementRunReads, delay: judgementRunDelay
        ) { reportId, runId in
            guard isCurrent() else { throw CancellationError() }
            let run: ModerationReportJudgementRunResponse = try await client.send(
                .moderationReportJudgementRun(reportId: reportId, runId: runId)
            )
            guard isCurrent(), run.runId == runId else { throw CancellationError() }
            switch run.status {
            case .active:
                return run
            case .failed, .expired:
                judgementAdmissions.remove(reportId, owner: judgementOwner, token: token)
            case .succeeded:
                guard let judgementId = run.judgementId,
                      !judgementId.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return run }
                let detail = try await client.fetchModerationReport(reportId: reportId)
                guard isCurrent() else { throw CancellationError() }
                guard detail.report.id == reportId, detail.report.entityId == report.entityId,
                      detail.report.entityType == report.entityType,
                      let judgement = detail.judgement,
                      !judgement.id.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return run }
                defer { judgementAdmissions.remove(reportId, owner: judgementOwner, token: token) }
                guard judgement.id == judgementId else {
                    // The detail is the current report projection when another judgement supersedes this run.
                    savedJudgements[detail.report.id] = judgement
                    return run
                }
                savedJudgements[reportId] = judgement
            }
            return run
        }
    }
}
