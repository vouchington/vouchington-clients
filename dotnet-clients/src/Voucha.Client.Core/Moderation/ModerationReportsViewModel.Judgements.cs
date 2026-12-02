using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Moderation;

public sealed partial class ModerationReportsViewModel
{
  public ModerationReportDetailJudgement? SavedJudgement(string reportId) =>
      savedJudgements.TryGetValue(reportId, out var saved) && saved.ConfirmedRunId is not null ? saved.Judgement : null;

  public ModerationReportDetailJudgement? CurrentJudgement(string reportId) =>
      savedJudgements.TryGetValue(reportId, out var saved) ? saved.Judgement : null;

  public bool IsJudgementPending(string reportId) => judgementAdmissions.Contains(judgementOwner, reportId);

  public bool HasAdmittedJudgementRun(string reportId) =>
      judgementAdmissions.TryGet(judgementOwner, reportId, out var admission) && admission.RunId is not null;

  public async Task<bool> RerunJudgementAsync(string reportId, CancellationToken cancellationToken = default)
  {
    var origin = FindStaffReport(reportId);
    if (!IsStaff || origin is null || IsQueueInteractionBlocked) return false;
    cancellationToken.ThrowIfCancellationRequested();
    var revision = generation;
    if (judgementOwner is null)
    {
      rowErrors[reportId] = UiText.Localized(UiMessageKey.NativeSwiftModerationReportsActionUnavailable);
      OnPropertyChanged(nameof(RowErrors));
      return false;
    }
    if (!judgementAdmissions.TryAdmit(judgementOwner, reportId, out var reserved)) return false;
    return await RunActionAsync(reportId, async () =>
    {
      ModerationReportJudgementResponse admission;
      try
      {
        // Keep the acknowledgement recoverable when the page stops waiting for reads.
        admission = await service.RerunReportJudgementAsync(reportId, CancellationToken.None).ConfigureAwait(true);
      }
      catch (HttpRequestException error) when (error.StatusCode is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError &&
          error.StatusCode != HttpStatusCode.RequestTimeout)
      {
        judgementAdmissions.Remove(judgementOwner, reportId, reserved.Token);
        throw;
      }
      if (!admission.Queued)
      {
        judgementAdmissions.Remove(judgementOwner, reportId, reserved.Token);
        return;
      }
      if (string.IsNullOrEmpty(admission.RunId)) return;
      judgementAdmissions.SetRunId(judgementOwner, reportId, reserved.Token, admission.RunId);
      await ReadAdmittedJudgementAsync(origin, admission.RunId, reserved.Token, revision, cancellationToken).ConfigureAwait(true);
    }).ConfigureAwait(true);
  }

  public async Task<bool> RefreshPendingJudgementAsync(string reportId, CancellationToken cancellationToken = default)
  {
    if (!IsStaff || FindStaffReport(reportId) is not { } origin || IsQueueInteractionBlocked ||
        !judgementAdmissions.TryGet(judgementOwner, reportId, out var admission) ||
        admission.RunId is not { } runId) return false;
    var revision = generation;
    return await RunActionAsync(reportId, () =>
        ReadAdmittedJudgementAsync(origin, runId, admission.Token, revision, cancellationToken)).ConfigureAwait(true);
  }

  private Task ReadAdmittedJudgementAsync(StaffModerationReport origin, string runId, Guid token, int revision, CancellationToken cancellationToken)
  {
    var reportId = origin.Id;
    return ReportJudgementRunReconciliation.ReadAsync(reportId, runId, judgementRunReads, judgementRunDelay,
        async (id, admittedRun, cancellation) =>
        {
          EnsureCurrent();
          var run = await service.GetReportJudgementRunAsync(id, admittedRun, cancellation).ConfigureAwait(true);
          EnsureCurrent();
          if (!string.Equals(run.RunId, admittedRun, StringComparison.Ordinal)) throw new OperationCanceledException();
          if (run.Status is ModerationRunStatus.Failed or ModerationRunStatus.Expired)
            judgementAdmissions.Remove(judgementOwner, id, token);
          else if (run.Status == ModerationRunStatus.Succeeded && !string.IsNullOrWhiteSpace(run.JudgementId))
          {
            var detail = await service.GetReportAsync(id, cancellation).ConfigureAwait(true);
            EnsureCurrent();
            if (detail.Report is { } report && detail.Judgement is { } judgement &&
                report.Id == id && report.EntityType == origin.EntityType && report.EntityId == origin.EntityId &&
                !string.IsNullOrWhiteSpace(judgement.Id))
            {
              savedJudgements[id] = (judgement, judgement.Id == run.JudgementId ? admittedRun : null);
              judgementAdmissions.Remove(judgementOwner, id, token);
              OnPropertyChanged(nameof(StaffReports));
            }
          }
          return run;

          void EnsureCurrent()
          {
            cancellation.ThrowIfCancellationRequested();
            if (revision != generation || FindStaffReport(id) is null ||
                !judgementAdmissions.TryGet(judgementOwner, id, out var current) || current.Token != token)
              throw new OperationCanceledException();
          }
        }, cancellationToken);
  }
}
