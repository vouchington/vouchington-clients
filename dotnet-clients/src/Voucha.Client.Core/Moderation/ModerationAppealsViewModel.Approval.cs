using System.Net;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Moderation;

public sealed partial class ModerationAppealsViewModel
{
  private readonly HashSet<string> approvalConflicts = new(StringComparer.Ordinal);

  private bool CanApplyApproval => CanAccess && activeMutationOwnerRevision == Volatile.Read(ref accountRevision);

  public bool NeedsApprovalRefresh(string id) => approvalConflicts.Contains(id);

  private async Task ApproveReviewedResponseAsync(string id, string draft, CancellationToken cancellationToken)
  {
    if (!CanApplyApproval) return;
    try
    {
      var approved = await service.ApproveAsync(id, draft, cancellationToken).ConfigureAwait(true);
      if (!CanApplyApproval) return;
      Replace(approved.Appeal);
    }
    catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
    {
      if (!CanApplyApproval) return;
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
    var response = await service.FetchAppealAsync(id, primary: true, cancellationToken).ConfigureAwait(true);
    cancellationToken.ThrowIfCancellationRequested();
    if (!CanApplyApproval) return;
    if (response.Appeal.Id != id || !response.Appeal.IsStaffDetail)
      throw new InvalidOperationException(localization.Localize(UiMessageKey.NativeSwiftModerationReportsActionFailed));
    approvalConflicts.Remove(id);
    Replace(response.Appeal);
    ErrorMessage = localization.Localize(UiMessageKey.SharedModerationApprovalConflict);
  }
}
