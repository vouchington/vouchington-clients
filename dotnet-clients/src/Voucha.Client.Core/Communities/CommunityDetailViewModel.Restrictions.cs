using Voucha.Client.Core.Api;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  private int restrictionRequestId;
  private bool restrictionsLoaded;

  public CommunityRestrictionStatus RestrictionStatus { get; private set; }

  /// <summary>Only active restrictions can be lifted.</summary>
  public bool CanLiftRestrictions => RestrictionStatus == CommunityRestrictionStatus.Active;

  public bool ShowsNoPastRestrictions =>
      RestrictionStatus == CommunityRestrictionStatus.Past && restrictionsLoaded &&
      RestrictionRows.Count == 0 && !HasMoreCommunityList;

  public async Task SelectRestrictionStatusAsync(
      CommunityRestrictionStatus status, CancellationToken cancellationToken = default)
  {
    if (status == RestrictionStatus) return;
    ResetRestrictions(status);
    ErrorMessage = null;
    if (State == LoadState.Error) CompleteLoad();
    await LoadSelectedSectionAsync(cancellationToken).ConfigureAwait(true);
  }

  public async Task LoadRestrictionsAsync(CancellationToken cancellationToken = default) =>
      await TryLoadRestrictionsAsync(cancellationToken).ConfigureAwait(true);

  private void ResetRestrictions(CommunityRestrictionStatus status)
  {
    RestrictionStatus = status;
    Interlocked.Increment(ref restrictionRequestId);
    InvalidateCommunityListRequests();
    restrictionsLoaded = false;
    RestrictionRows = [];
    SetCommunityContinuation(null);
    OnPropertyChanged(nameof(RestrictionStatus));
    OnPropertyChanged(nameof(RestrictionRows));
    OnPropertyChanged(nameof(ShowsNoPastRestrictions));
    if (SelectedSection == CommunityDetailSurfaceSection.Restrictions) Moderation = [];
  }

  /// <summary>Loads the first page; false when a newer request or tab made this response stale.</summary>
  [System.Diagnostics.CodeAnalysis.SuppressMessage(
      "Design",
      "CA1031:Do not catch general exception types",
      Justification = "A superseded request's failure must not reach the current tab; current failures propagate.")]
  private async Task<bool> TryLoadRestrictionsAsync(CancellationToken cancellationToken)
  {
    InvalidateCommunityListRequests();
    SetCommunityContinuation(null);
    var request = Interlocked.Increment(ref restrictionRequestId);
    var revision = Volatile.Read(ref communityListRevision);
    bool IsCurrent() => request == Volatile.Read(ref restrictionRequestId) &&
        revision == Volatile.Read(ref communityListRevision);

    CommunityRestrictionsResponse response;
    try
    {
      response = await service.FetchRestrictionsPageAsync(
          communityIdOrSlug, RestrictionStatus, null, cancellationToken).ConfigureAwait(true);
    }
    catch (Exception) when (!IsCurrent())
    {
      return false;
    }
    if (!IsCurrent()) return false;

    RestrictionRows = RestrictionRowsFrom(response).ToArray();
    restrictionsLoaded = true;
    OnPropertyChanged(nameof(RestrictionRows));
    SetCommunityContinuation(RestrictionContinuation(response));
    OnPropertyChanged(nameof(ShowsNoPastRestrictions));
    return true;
  }

  private IEnumerable<CommunityRestrictionRow> RestrictionRowsFrom(CommunityRestrictionsResponse response) =>
      response.Results
          .Select(reference => reference.Id)
          .Where(id => id is not null && response.CommunityRestrictions.ContainsKey(id))
          .Select(id => CommunityRestrictionRow.FromRestriction(
              response.CommunityRestrictions[id!], RestrictionStatus));

  private static string? RestrictionContinuation(CommunityRestrictionsResponse response) =>
      response.PageInfo.HasNextPage ? response.PageInfo.EndCursor : null;
}
