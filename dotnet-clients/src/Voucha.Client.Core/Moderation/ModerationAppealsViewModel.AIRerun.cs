using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Moderation;

public sealed partial class ModerationAppealsViewModel
{
  public bool IsAIRerunPending(ModerationAppeal appeal)
  {
    ArgumentNullException.ThrowIfNull(appeal);
    return CanAccess && admissionStore.Contains(admissionOwner, appeal.Id);
  }

  public bool CanRefreshAIRerun(ModerationAppeal appeal)
  {
    ArgumentNullException.ThrowIfNull(appeal);
    return CanAccess && !IsMutating && appeal.Status == ModerationAppealStatus.Pending &&
        Appeals.Any(item => item.Id == appeal.Id) && IsAIRerunPending(appeal);
  }

  public Task RefreshPendingAIRerunAsync(
      ModerationAppeal appeal,
      CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(appeal);
    if (!CanRefreshAIRerun(appeal) || !admissionStore.TryGet(admissionOwner, appeal.Id, out var admission))
      return Task.CompletedTask;
    var revision = Volatile.Read(ref loadRevision);
    var ownerRevision = Volatile.Read(ref accountRevision);
    return AwaitMutationAsync(appeal.Id, async () =>
    {
      if (admission.RunId is null)
      {
        var current = (await service.FetchAppealAsync(appeal.Id, cancellationToken: cancellationToken)
            .ConfigureAwait(true)).Appeal;
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsCurrentAIRerun(appeal.Id, admission, revision, ownerRevision, current)) return;
        if (!admission.IsReconciled(current)) throw new TimeoutException(localization.Localize(
            UiMessageKey.NativeSwiftReviewDisputesRerunStillProcessing));
        ClearPendingAIRerun(appeal.Id, admission.Token);
        Replace(current, preserveUnconfirmedDirtyDraft: true);
        return;
      }
      var run = await service.FetchAIRerunAsync(appeal.Id, admission.RunId, cancellationToken)
          .ConfigureAwait(true);
      cancellationToken.ThrowIfCancellationRequested();
      if (!IsCurrentAIRerunContext(appeal.Id, admission, revision, ownerRevision)) return;
      if (!string.Equals(run.RunId, admission.RunId, StringComparison.Ordinal))
        throw new TimeoutException(localization.Localize(
            UiMessageKey.NativeSwiftReviewDisputesRerunStillProcessing));
      if (run.Status is ModerationRunStatus.Failed or ModerationRunStatus.Expired)
      {
        RecordObservedRunEnd(appeal.Id, run, admission);
        ClearPendingAIRerun(appeal.Id, admission.Token);
        ErrorMessage = localization.Localize(UiMessageKey.NativeSwiftModerationReportsActionFailed);
        return;
      }
      if (run.Status != ModerationRunStatus.Succeeded) throw new TimeoutException(localization.Localize(
          UiMessageKey.NativeSwiftReviewDisputesRerunStillProcessing));
      var refreshed = (await service.FetchAppealAsync(appeal.Id, cancellationToken: cancellationToken)
          .ConfigureAwait(true)).Appeal;
      cancellationToken.ThrowIfCancellationRequested();
      if (!IsCurrentAIRerun(appeal.Id, admission, revision, ownerRevision, refreshed)) return;
      if (!admission.IsReconciled(refreshed))
        throw new TimeoutException(localization.Localize(
            UiMessageKey.NativeSwiftReviewDisputesRerunStillProcessing));
      ClearPendingAIRerun(appeal.Id, admission.Token);
      Replace(refreshed, preserveUnconfirmedDirtyDraft: true);
    }, cancellationToken);
  }

  private bool IsCurrentAIRerun(
      string appealId,
      AppealAIRerunAdmissionStore.Admission admission,
      int revision,
      int ownerRevision,
      ModerationAppeal refreshed) =>
      refreshed.Id == appealId &&
      IsCurrentAIRerunContext(appealId, admission, revision, ownerRevision);

  private bool IsCurrentAIRerunContext(
      string appealId,
      AppealAIRerunAdmissionStore.Admission admission,
      int revision,
      int ownerRevision) =>
      CanAccess && ownerRevision == Volatile.Read(ref accountRevision) &&
      revision == Volatile.Read(ref loadRevision) &&
      SelectedStatus == ModerationAppealStatus.Pending &&
      Appeals.Any(item => item.Id == appealId) &&
      admissionStore.TryGet(admissionOwner, appealId, out var current) && current == admission;

  private void ReconcileAIReruns(IEnumerable<ModerationAppeal> loaded)
  {
    admissionStore.Reconcile(admissionOwner, loaded);
    OnPropertyChanged(nameof(Appeals));
  }

  private void ReconcileCurrentMutation(ModerationAppeal appeal, Guid? token)
  {
    if (token is not { } expected ||
        !admissionStore.TryGet(admissionOwner, appeal.Id, out var current) ||
        current.Token != expected || !current.IsReconciled(appeal)) return;
    ClearPendingAIRerun(appeal.Id, expected);
  }

  private bool TrySetPendingAIRerun(
      ModerationAppeal appeal,
      out AppealAIRerunAdmissionStore.Admission admission)
  {
    if (!admissionStore.TryAdmit(admissionOwner, appeal, out admission)) return false;
    OnPropertyChanged(nameof(Appeals));
    return true;
  }

  private void ClearPendingAIRerun(string appealId, Guid token)
  {
    admissionStore.Remove(admissionOwner, appealId, token);
    OnPropertyChanged(nameof(Appeals));
  }

  private void OnAdmissionChanged(AppealAIRerunAdmissionStore.OwnerKey owner, string appealId)
  {
    if (Volatile.Read(ref admissionObserverDisposed) != 0 || admissionOwner != owner) return;
    DispatchBoundState(() => PublishAdmissionChanged(owner, appealId));
  }

  private void PublishAdmissionChanged(AppealAIRerunAdmissionStore.OwnerKey owner, string appealId)
  {
    if (Volatile.Read(ref admissionObserverDisposed) != 0 || admissionOwner != owner ||
        !CanAccess || !Appeals.Any(item => item.Id == appealId)) return;
    OnPropertyChanged(nameof(Appeals));
  }

  private void OnViewerChanged(object? sender, NavigationViewerChangedEventArgs args)
  {
    if (Volatile.Read(ref admissionObserverDisposed) != 0 || viewer.HasSameIdentityAccess(args.Viewer)) return;
    _ = Interlocked.Increment(ref accountRevision);
    _ = Interlocked.Increment(ref loadRevision);
    DispatchBoundState(ResetForViewerChange);
  }

  private void DispatchBoundState(Action action)
  {
    if (uiDispatcher is not null)
    {
      uiDispatcher.Dispatch(action);
    }
    else if (uiSynchronizationContext is not null && SynchronizationContext.Current != uiSynchronizationContext)
    {
      uiSynchronizationContext.Post(_ => action(), null);
    }
    else
    {
      action();
    }
  }

  private void ResetForViewerChange()
  {
    if (Volatile.Read(ref admissionObserverDisposed) != 0) return;
    OnPropertyChanged(nameof(CanCalibrate));
    Calibration?.Reset();
    Classifiers?.ClearClassifiers();
    OnPropertyChanged(nameof(CanAccess));
    drafts.Clear();
    dirtyDraftIds.Clear();
    approvalConflicts.Clear();
    ambiguousDeliveryIds.Clear();
    Appeals = [];
    Summaries = [];
    State = LoadState.Idle;
    ErrorMessage = null;
    OnPropertyChanged(nameof(Appeals));
  }

}
