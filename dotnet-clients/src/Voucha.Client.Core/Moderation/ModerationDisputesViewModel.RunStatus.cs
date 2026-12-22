using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Moderation;

public sealed partial class ModerationDisputesViewModel
{
  /// <summary>
  /// Status copy for the exact AI draft run staff requested. While a re-run is pending, a
  /// server-reported status only applies when the dispute names the queued run, so a stale row
  /// never borrows an older run's outcome. A succeeded run has no copy.
  /// </summary>
  public UiMessageKey? AIDraftStatusKey(ModerationDispute dispute)
  {
    ArgumentNullException.ThrowIfNull(dispute);
    if (!CanAccess) return null;
    if (TryGetPendingRerun(dispute.Id, out var pending))
    {
      var exact = pending.RunId is not null &&
          string.Equals(dispute.AiDraftRequestedRunId, pending.RunId, StringComparison.Ordinal);
      return exact && dispute.AiDraftRequestedRunStatus is { } status
          ? KeyFor(status)
          : KeyFor(ModerationRunStatus.Active);
    }
    return dispute.AiDraftRequestedRunStatus is { } reported ? KeyFor(reported) : null;
  }

  private bool TryGetPendingRerun(string disputeId, out ReportJudgementAdmissionStore.Admission pending)
  {
    pending = null!;
    return CanAccess && admissionStore.TryGet(admissionOwner, disputeId, out pending);
  }

  // Only the admitted run's own draft or end settles a re-run, apart from a change that means
  // the dispute can no longer be re-run.
  private static bool SettlesRerun(
      ReportJudgementAdmissionStore.Admission pending, ModerationDispute dispute) =>
      pending.RunId is not null &&
      string.Equals(dispute.AiDraftRunId, pending.RunId, StringComparison.Ordinal) ||
      EndedRunKey(pending, dispute) is not null ||
      dispute.ApprovedAt is not null ||
      dispute.SentAt is not null ||
      dispute.Status != ModerationDisputeStatus.Pending;

  private static UiMessageKey? EndedRunKey(
      ReportJudgementAdmissionStore.Admission pending, ModerationDispute dispute) =>
      pending.RunId is not null &&
      string.Equals(dispute.AiDraftRequestedRunId, pending.RunId, StringComparison.Ordinal) &&
      dispute.AiDraftRequestedRunStatus is
          ModerationRunStatus.Failed or ModerationRunStatus.Expired
          ? KeyFor(dispute.AiDraftRequestedRunStatus.Value)
          : null;

  private void ReleaseRerun(ModerationDispute dispute)
  {
    if (TryGetPendingRerun(dispute.Id, out var pending) && SettlesRerun(pending, dispute))
      admissionStore.Remove(admissionOwner, dispute.Id, pending.Token);
  }

  private void ReportEndedRun(
      ReportJudgementAdmissionStore.Admission pending, ModerationDispute dispute)
  {
    if (EndedRunKey(pending, dispute) is { } ended) SetError(ended);
  }

  private async Task EnqueueRerunAsync(string disputeId, Guid token)
  {
    ModerationDisputeQueueResponse queued;
    try
    {
      // Not cancelled with the page: only this response names the admitted run.
      queued = await service.RerunResolutionDraftAsync(
          disputeId,
          CancellationToken.None).ConfigureAwait(true);
    }
    catch (Exception ex) when (!IsAmbiguous(ex))
    {
      admissionStore.Remove(admissionOwner, disputeId, token);
      throw;
    }
    if (!queued.Queued)
    {
      admissionStore.Remove(admissionOwner, disputeId, token);
      throw new InvalidOperationException(localization.Localize(
          UiMessageKey.NativeSwiftReviewDisputesRerunNotQueued));
    }
    _ = admissionStore.SetRunId(admissionOwner, disputeId, token, queued.RunId);
    OnPropertyChanged(nameof(Disputes));
  }

  private static UiMessageKey? KeyFor(ModerationRunStatus status) => status switch
  {
    ModerationRunStatus.Failed => UiMessageKey.NativeSwiftReviewDisputesRerunFailed,
    ModerationRunStatus.Expired => UiMessageKey.NativeSwiftReviewDisputesRerunExpired,
    ModerationRunStatus.Active => UiMessageKey.NativeSwiftReviewDisputesRerunStillProcessing,
    _ => null,
  };
}
