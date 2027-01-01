using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Moderation;

public sealed partial class ModerationDisputesViewModel
{
  public Task LoadAsync(CancellationToken cancellationToken = default) =>
      CanAccess && !IsLoading
          ? LoadPageAsync(replace: true, cancellationToken)
          : Task.CompletedTask;

  public Task LoadMoreAsync(CancellationToken cancellationToken = default) =>
      CanAccess && HasMore && !IsLoading
          ? LoadPageAsync(replace: false, cancellationToken)
          : Task.CompletedTask;

  public async Task SelectStatusAsync(
      ModerationDisputeStatus status,
      CancellationToken cancellationToken = default)
  {
    if (status == SelectedStatus) return;
    _ = Interlocked.Increment(ref loadRevision);
    SelectedStatus = status;
    Disputes = [];
    Summaries = [];
    endCursor = null;
    HasMore = false;
    State = LoadState.Idle;
    SetError(null);
    await LoadAsync(cancellationToken).ConfigureAwait(true);
  }

  public async Task RefreshAmbiguousAsync(
      string disputeId,
      CancellationToken cancellationToken = default)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(disputeId);
    if (!CanAccess || IsMutating || !Disputes.Any(row => row.Id == disputeId)) return;
    var held = TryGetPendingRerun(disputeId, out var pending) ? pending : null;
    if (held is null && !ambiguousMutationIds.Contains(disputeId)) return;
    _ = await MutateAsync(disputeId, async () =>
    {
      var dispute = (await service.FetchDisputeAsync(
          disputeId,
          cancellationToken: cancellationToken).ConfigureAwait(true)).Dispute;
      if (!CanAccess || dispute.Id != disputeId) return;
      var wasAmbiguous = ambiguousMutationIds.Remove(disputeId);
      if (held is not null && !SettlesRerun(held, dispute) && !wasAmbiguous) return;
      Replace(dispute, preserveUnconfirmedDirtyDraft: true);
      if (held is not null) ReportEndedRun(held, dispute);
    }, cancellationToken).ConfigureAwait(true);
  }

  private async Task LoadPageAsync(bool replace, CancellationToken cancellationToken)
  {
    var revision = Interlocked.Increment(ref loadRevision);
    var expectedMutationOutcomeRevision = Volatile.Read(ref mutationOutcomeRevision);
    var expectedStatus = SelectedStatus;
    var cursor = replace ? null : endCursor;
    State = LoadState.Loading;
    SetError(null);
    try
    {
      var response = await service.FetchDisputesAsync(
          expectedStatus,
          cursor,
          cancellationToken: cancellationToken).ConfigureAwait(true);
      if (!IsCurrent(revision, expectedMutationOutcomeRevision, expectedStatus)) return;
      Summaries = replace
          ? Deduplicate(response.Disputes)
          : Merge(Summaries, response.Disputes);
      endCursor = response.PageInfo.EndCursor;
      HasMore = response.PageInfo.HasMorePages;
      State = LoadState.Loaded;
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
      if (IsCurrent(revision, expectedMutationOutcomeRevision, expectedStatus))
        State = Summaries.Count == 0 ? LoadState.Idle : LoadState.Loaded;
    }
    catch (Exception exception) when (exception is not OperationCanceledException)
    {
      if (!IsCurrent(revision, expectedMutationOutcomeRevision, expectedStatus)) return;
      SetError(UiMessageKey.NativeSwiftModerationReportsActionFailed);
      State = Summaries.Count == 0 ? LoadState.Error : LoadState.Loaded;
    }
    catch (OperationCanceledException)
    {
      if (!IsCurrent(revision, expectedMutationOutcomeRevision, expectedStatus)) return;
      SetError(UiMessageKey.NativeSwiftModerationReportsActionFailed);
      State = Summaries.Count == 0 ? LoadState.Error : LoadState.Loaded;
    }
  }

  private bool IsCurrent(
      int revision,
      int expectedMutationOutcomeRevision,
      ModerationDisputeStatus status) =>
      revision == Volatile.Read(ref loadRevision) &&
      expectedMutationOutcomeRevision == Volatile.Read(ref mutationOutcomeRevision) &&
      status == SelectedStatus;

  private static ModerationDisputeSummary[] Deduplicate(
      IEnumerable<ModerationDisputeSummary> source) =>
      source.DistinctBy(dispute => dispute.Id, StringComparer.Ordinal).ToArray();

  private static ModerationDisputeSummary[] Merge(
      IEnumerable<ModerationDisputeSummary> existing,
      IEnumerable<ModerationDisputeSummary> additions) =>
      existing.Concat(additions)
          .DistinctBy(dispute => dispute.Id, StringComparer.Ordinal)
          .ToArray();
}
