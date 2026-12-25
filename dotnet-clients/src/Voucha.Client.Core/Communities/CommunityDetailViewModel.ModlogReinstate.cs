using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

/// <summary>One reinstate at a time, even across reloads, and the answer shown on its row.</summary>
public sealed record CommunityModlogReinstateState(
    string? SendingRowId = null,
    string? ResultRowId = null,
    UiText? Result = null,
    bool ReturnedToQueue = false);

public sealed partial class CommunityDetailViewModel
{
  private CommunityModlogReinstateState modlogReinstate = new();

  public CommunityModlogReinstateState ModlogReinstate
  {
    get => modlogReinstate;
    private set => SetProperty(ref modlogReinstate, value);
  }

  public async Task<bool> ReinstateModlogPostAsync(string rowId, CancellationToken cancellationToken = default)
  {
    var sourceKey = Moderation.FirstOrDefault(row => string.Equals(row.Id, rowId, StringComparison.Ordinal))
        ?.Modlog?.ReinstateSourceKey;
    if (SelectedSection != CommunityDetailSurfaceSection.Modlog || sourceKey is null ||
        ModlogReinstate.SendingRowId is not null)
    {
      return false;
    }

    var community = communityIdOrSlug;
    var isCurrent = CaptureModlogContext();

    ModlogReinstate = new(SendingRowId: rowId);
    try
    {
      var response = await service.RecordAutomodFeedbackAsync(
          community,
          sourceKey,
          new CommunityAutomodFeedbackRequest("false_positive", "reinstate"),
          cancellationToken).ConfigureAwait(true);
      if (!isCurrent()) return false;
      // The label is saved either way, but the post can stay removed.
      // A returned post waits for approval again, so it is not reported as published.
      var returned = response.AppliedAction && response.ReturnedToQueue == true;
      var message = !response.AppliedAction
          ? UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewPanelPostNotReinstatedC4a8f631
          : returned
              ? UiMessageKey.ModerationModlogReturnedToQueue
              : UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewPanelPostReinstated7ba8307f;
      ModlogReinstate = new(rowId, rowId, UiText.Localized(message), returned);
      await RefreshModlogRowsAsync(community, isCurrent, cancellationToken).ConfigureAwait(true);
      return response.AppliedAction;
    }
    catch (Exception ex) when (IsModlogRequestFailure(ex))
    {
      if (!isCurrent()) return false;
      // A refusal saved nothing. Otherwise the server can have applied a reinstate whose reply is lost, so the
      // history read again decides what is said.
      var refused = ex is HttpRequestException http && (int?)http.StatusCode is >= 400 and < 500 and not 408;
      await RefreshModlogRowsAsync(community, isCurrent, cancellationToken).ConfigureAwait(true);
      if (isCurrent() &&
          (refused || Moderation.Any(row => row.Id == rowId && row.Modlog?.ReinstateSourceKey is not null)))
      {
        ModlogReinstate = new(rowId, rowId, UiText.Localized(
            UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewPanelFailedToSaveAutomodReviewC1bee2b5));
      }
      return false;
    }
    finally
    {
      // Only this request can hold the slot, so it releases it even when its answer is stale.
      ModlogReinstate = ModlogReinstate with { SendingRowId = null };
    }
  }

  /// <summary>
  /// Captured before a history request. False once a newer load, another community, another account or another section
  /// has replaced what the request was for.
  /// </summary>
  private Func<bool> CaptureModlogContext()
  {
    var revision = Volatile.Read(ref communityListRevision);
    var community = communityIdOrSlug;
    var viewer = sessionStore?.Current.Identity?.Id;
    return () =>
        revision == Volatile.Read(ref communityListRevision) &&
        string.Equals(community, communityIdOrSlug, StringComparison.Ordinal) &&
        string.Equals(viewer, sessionStore?.Current.Identity?.Id, StringComparison.Ordinal) &&
        SelectedSection == CommunityDetailSurfaceSection.Modlog;
  }

  private static bool IsModlogRequestFailure(Exception ex) =>
      ex is HttpRequestException or JsonException or NotSupportedException or OperationCanceledException;

  /// <summary>
  /// Reads the loaded history again, far enough to keep every row already on screen. The rows stay as they are when a
  /// page fails or repeats a cursor.
  /// </summary>
  private async Task RefreshModlogRowsAsync(
      string community,
      Func<bool> isCurrent,
      CancellationToken cancellationToken)
  {
    var rows = new List<CommunitySummaryRow>();
    var cursors = new HashSet<string>(StringComparer.Ordinal);
    string? cursor = null;
    bool hasMore;
    try
    {
      do
      {
        var page = await service.FetchModlogPageAsync(community, cursor, cancellationToken).ConfigureAwait(true);
        if (!isCurrent()) return;
        rows.AddRange(ModlogRows(page));
        hasMore = page.PageInfo.HasMorePages && page.PageInfo.EndCursor is not null;
        cursor = page.PageInfo.EndCursor;
        if (hasMore && !cursors.Add(cursor!)) return;
      }
      while (hasMore && Moderation is [.., var last] && !rows.Any(row => row.Id == last.Id));
    }
    catch (Exception ex) when (IsModlogRequestFailure(ex))
    {
      return;
    }

    ReplaceModlogRows(rows.DistinctBy(row => row.Id).ToArray(), hasMore ? cursor : null);
  }
}
