using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  public Task LoadAsync(string idOrSlug, CancellationToken cancellationToken = default) =>
      LoadDetailAsync(idOrSlug, cancellationToken);

  /// <summary>False when a moderation history load was replaced while it waited, so its caller stops too.</summary>
  private async Task<bool> LoadDetailAsync(string idOrSlug, CancellationToken cancellationToken)
  {
    if (string.IsNullOrWhiteSpace(idOrSlug))
    {
      throw new ArgumentException("Value cannot be empty.", nameof(idOrSlug));
    }

    ResetAgentPromptContext();
    Interlocked.Increment(ref communityContextRevision);
    communityIdOrSlug = idOrSlug;
    var isCurrent = SelectedSection == CommunityDetailSurfaceSection.Modlog
        ? CaptureModlogContext()
        : static () => true;
    BeginLoad();
    try
    {
      var detail = await service.FetchDetailAsync(idOrSlug, cancellationToken).ConfigureAwait(true);
      if (!isCurrent()) return false;
      ApplyDetail(detail);
      if (Membership is null && (HasPendingApplication || (Community?.Visibility != "public" && !CanManageCommunity)))
      {
        CompleteLoad();
        return true;
      }

      var membersTask = service.FetchMembersAsync(idOrSlug, cancellationToken);
      var postsTask = service.FetchPostsAsync(idOrSlug, cancellationToken);
      var countsTask = service.FetchListItemCountsAsync(idOrSlug, cancellationToken);
      await Task.WhenAll(membersTask, postsTask, countsTask).ConfigureAwait(true);

      var membersResponse = await membersTask.ConfigureAwait(true);
      var postsResponse = await postsTask.ConfigureAwait(true);
      var counts = await countsTask.ConfigureAwait(true);
      if (!isCurrent()) return false;
      ApplyMembers(membersResponse);
      ApplyPosts(postsResponse);
      ApplyInitialCommunityPagination(membersResponse, postsResponse);
      ListItemCounts = counts;
      CompleteLoad();
    }
    catch (OperationCanceledException)
    {
      if (isCurrent()) State = LoadState.Idle;
    }
    catch (Exception ex) when (!isCurrent() || HandleLoadException(ex))
    {
    }
    return isCurrent();
  }

  private void BeginLoad()
  {
    State = LoadState.Loading;
    ErrorMessage = null;
    Community = null;
    Owner = null;
    Membership = null;
    CommunityMetrics = null;
    ListItemCounts = null;
    Members = [];
    Posts = [];
    HasPendingApplication = false;
  }

  private void CompleteLoad() => State = LoadState.Loaded;
}
