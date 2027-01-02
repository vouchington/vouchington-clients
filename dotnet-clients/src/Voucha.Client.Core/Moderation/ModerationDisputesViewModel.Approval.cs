using System.Net;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Moderation;

public sealed partial class ModerationDisputesViewModel
{
  private readonly HashSet<string> approvalConflicts = new(StringComparer.Ordinal);

  public bool NeedsApprovalRefresh(string id) => approvalConflicts.Contains(id);

  private async Task ApproveReviewedResponseAsync(string id, string draft, CancellationToken cancellationToken)
  {
    if (!CanAccess) return;
    try
    {
      var approved = await service.ApproveAsync(id, draft, cancellationToken).ConfigureAwait(true);
      if (!CanAccess) return;
      Replace(approved.Dispute);
    }
    catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
    {
      if (!CanAccess) return;
      approvalConflicts.Add(id);
      await ReadConflictingResponseAsync(id, cancellationToken).ConfigureAwait(true);
    }
  }

  public Task RefreshApprovalAsync(string id, CancellationToken cancellationToken = default) =>
      CanAccess && NeedsApprovalRefresh(id)
          ? AwaitMutationAsync(id, () => ReadConflictingResponseAsync(id, cancellationToken), cancellationToken)
          : Task.CompletedTask;

  private async Task ReadConflictingResponseAsync(string id, CancellationToken cancellationToken)
  {
    var response = await service.FetchDisputeAsync(id, primary: true, cancellationToken).ConfigureAwait(true);
    cancellationToken.ThrowIfCancellationRequested();
    if (!CanAccess) return;
    if (response.Dispute.Id != id || response.Dispute.AiDraftRequestedRunId is null)
      throw new InvalidOperationException(localization.Localize(UiMessageKey.NativeSwiftModerationReportsActionFailed));
    approvalConflicts.Remove(id);
    Replace(response.Dispute);
    SetError(UiMessageKey.SharedModerationApprovalConflict);
  }
}
