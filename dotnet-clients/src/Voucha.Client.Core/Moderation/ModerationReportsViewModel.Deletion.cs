using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Moderation;

public sealed partial class ModerationReportsViewModel
{
  private readonly Dictionary<string, string> failedDeletionTargets = new(StringComparer.Ordinal);

  public IEnumerable<UiText> MissingDeletionFailures => failedDeletionTargets
      .Where(pair => Mode == ModerationReportsMode.Flat && FindStaffReport(pair.Key) is null && rowErrors.ContainsKey(pair.Key))
      .Select(pair => UiText.Joined(" · ", [UiText.ProtocolValue(pair.Value), rowErrors[pair.Key]]));

  public IReadOnlyList<UiText> DeletionNotice { get; private set; } = [];
  public int QueueGeneration => generation;

  private static bool IsDeletionConflict(Exception? error) =>
      error is VouchaApiException { StatusCode: HttpStatusCode.Conflict };

  private async Task DeleteReportedTargetAsync(StaffModerationReport report, CancellationToken cancellationToken)
  {
    failedDeletionTargets.Clear();
    PostDeletionResponse response;
    try
    {
      response = await service.DeleteReportTargetAsync(
          report.EntityId, report.RemovedFromCommunity == true, cancellationToken).ConfigureAwait(true);
    }
    catch (VouchaApiException ex) when (IsDeletionConflict(ex))
    {
      failedDeletionTargets[report.Id] = report.EntityId;
      selectedIds.Remove(report.Id);
      await RefreshDeletionStateAsync(cancellationToken).ConfigureAwait(true);
      throw;
    }
    await ApplySuccessfulMutationAsync(
        AllStaffReports().Where(item => item.EntityId == report.EntityId).Select(item => item.Id),
        cancellationToken).ConfigureAwait(true);
    var removed = response.Outcome == PostDeletionOutcome.RemovedFromCommunity;
    if (removed && Mode == ModerationReportsMode.Flat)
    {
      await RefreshDeletionStateAsync(cancellationToken).ConfigureAwait(true);
    }
    ShowDeletionResult(removed ? 1 : 0, removed ? 0 : 1, false);
  }

  private async Task RefreshDeletionStateAsync(CancellationToken cancellationToken)
  {
    if (Mode == ModerationReportsMode.Grouped)
    {
      await RefreshAcceptedGroupedPagesAsync(Math.Max(groupedPageCount, 1), cancellationToken).ConfigureAwait(true);
      return;
    }
    try
    {
      await LoadStaffPageAsync(false, ++generation, cancellationToken).ConfigureAwait(true);
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
      ErrorMessage = ex.Message;
    }
  }

  private void ShowDeletionResult(int removed, int deleted, bool bulk)
  {
    var summary = bulk
        ? UiText.Localized(UiMessageKey.SharedPostDeletionSummary, ("removed", removed), ("deleted", deleted))
        : UiText.Localized(removed > 0 ? UiMessageKey.SharedPostDeletionRemoved : UiMessageKey.SharedPostDeletionDeleted);
    DeletionNotice = bulk && removed > 0 ? [summary, UiText.Localized(UiMessageKey.SharedPostDeletionAppeal)] : [summary];
    OnPropertyChanged(nameof(DeletionNotice));
  }
}
