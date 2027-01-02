using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  // Advanced by every community read and by nothing else, so switching section does not replace one.
  private int communityLoadRevision;

  public Task LoadAsync(string idOrSlug, CancellationToken cancellationToken = default) =>
      LoadDetailAsync(idOrSlug, cancellationToken);

  /// <summary>False when the load was replaced while it waited, so its caller stops too.</summary>
  private async Task<bool> LoadDetailAsync(string idOrSlug, CancellationToken cancellationToken)
  {
    if (string.IsNullOrWhiteSpace(idOrSlug))
    {
      throw new ArgumentException("Value cannot be empty.", nameof(idOrSlug));
    }

    var refreshSlot = SelectedSection == CommunityDetailSurfaceSection.AgentPrompts && communityIdOrSlug == idOrSlug &&
        (ClassifierSlot is not null || ClassifierSlotNotice is not null || IsClassifierSlotBusy);
    ResetAgentPromptContext();
    Interlocked.Increment(ref communityContextRevision);
    var loadRevision = Interlocked.Increment(ref communityLoadRevision);
    communityIdOrSlug = idOrSlug;
    var viewer = sessionStore?.Current.Identity?.Id;
    // The app starts signed out and finds its session while the first screens load, which replaces nothing.
    bool IsCurrent() =>
        loadRevision == Volatile.Read(ref communityLoadRevision) &&
        (viewer is null || string.Equals(viewer, sessionStore?.Current.Identity?.Id, StringComparison.Ordinal));
    newsBookmark = null;
    BeginLoad();
    try
    {
      var detail = await service.FetchDetailAsync(idOrSlug, cancellationToken).ConfigureAwait(true);
      if (!IsCurrent()) return SettleReplacedLoad(loadRevision);
      ApplyDetail(detail);
      if (refreshSlot)
      {
        await LoadClassifierSlotAsync(cancellationToken).ConfigureAwait(true);
        if (!IsCurrent()) return SettleReplacedLoad(loadRevision);
      }
      if (Membership is null && (HasPendingApplication || (Community?.Visibility != "public" && !CanManageCommunity)))
      {
        if (Community?.Visibility == "public")
        {
          await ReadNewsAsync(loadRevision, cancellationToken).ConfigureAwait(true);
          if (!IsCurrent()) return SettleReplacedLoad(loadRevision);
        }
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
      if (!IsCurrent()) return SettleReplacedLoad(loadRevision);
      ApplyMembers(membersResponse);
      ApplyPosts(postsResponse);
      ApplyInitialCommunityPagination(membersResponse, postsResponse);
      ListItemCounts = counts;
      await ReadNewsAsync(loadRevision, cancellationToken).ConfigureAwait(true);
      if (!IsCurrent()) return SettleReplacedLoad(loadRevision);
      CompleteLoad();
    }
    catch (OperationCanceledException)
    {
      if (IsCurrent()) State = LoadState.Idle;
    }
    catch (Exception ex) when (!IsCurrent() || HandleLoadException(ex))
    {
    }
    return IsCurrent() || SettleReplacedLoad(loadRevision);
  }

  /// <summary>
  /// Captured before a section read. False once a community read, another section or another account has replaced it,
  /// so its failure belongs to nobody on screen.
  /// </summary>
  private Func<bool> CaptureSectionContext()
  {
    var revision = Volatile.Read(ref communityContextRevision);
    var viewer = sessionStore?.Current.Identity?.Id;
    return () =>
        revision == Volatile.Read(ref communityContextRevision) &&
        (viewer is null || string.Equals(viewer, sessionStore?.Current.Identity?.Id, StringComparison.Ordinal));
  }

  /// <summary>
  /// A newer load owns the state. Without one the account changed and this screen may never read again, so the state
  /// must not stay loading.
  /// </summary>
  private bool SettleReplacedLoad(int loadRevision)
  {
    if (loadRevision == Volatile.Read(ref communityLoadRevision)) State = LoadState.Idle;
    return false;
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
