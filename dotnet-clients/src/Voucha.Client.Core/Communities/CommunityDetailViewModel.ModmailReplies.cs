using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  private sealed record ModmailRead(string Id, string? Route, Func<bool> IsCurrent, bool InboxOnly = false);
  private ModmailRead? pendingModmailRefresh;
  private string? resolvedModmailId;

  public bool NeedsModmailRefresh => PendingModmailRefresh is not null;

  private ModmailRead? PendingModmailRefresh
  {
    get => pendingModmailRefresh;
    set => SetPropertyAndNotify(ref pendingModmailRefresh, value, nameof(NeedsModmailRefresh));
  }

  public string? ResolvedModmailId
  {
    get => resolvedModmailId;
    private set => SetProperty(ref resolvedModmailId, value);
  }

  public Task RetryModmailRefreshAsync(CancellationToken cancellationToken = default) =>
      !IsLoading && PendingModmailRefresh is { } read && read.IsCurrent()
          ? RefreshModmailAsync(read, cancellationToken)
          : Task.CompletedTask;

  private async Task<bool> SubmitModmailReplyAsync(
      string id, string text, string? route, CancellationToken cancellationToken)
  {
    if (IsLoading || string.IsNullOrWhiteSpace(communityIdOrSlug) || id == ResolvedModmailId) return false;
    BeginMutation();
    var community = communityIdOrSlug;
    var member = sessionStore?.Current.MemberBinding;
    var isCurrentSection = CaptureSectionContext();
    var revision = Volatile.Read(ref communityListRevision);
    bool IsCurrent() => isCurrentSection() && member == sessionStore?.Current.MemberBinding &&
        revision == Volatile.Read(ref communityListRevision);
    var read = new ModmailRead(id, route, IsCurrent);
    try
    {
      await modmailReplies.SendAsync(
          id, text, key => service.SendModmailMessageAsync(communityIdOrSlug, id, text, key, cancellationToken),
          (communityIdOrSlug, member)).ConfigureAwait(true);
    }
    catch (Exception ex) when (IsModmailFailure(ex))
    {
      if (!IsCurrent()) return false;
      if (ex is HttpRequestException { StatusCode: HttpStatusCode.Conflict } &&
          await IsModmailResolvedAsync(id, cancellationToken).ConfigureAwait(true))
      {
        if (!IsCurrent()) return false;
        ResolvedModmailId = id;
        await RefreshModmailAsync(read, cancellationToken).ConfigureAwait(true);
      }
      else if (IsCurrent()) HandleActionException(ex);
      return false;
    }

    if (!IsCurrent())
    {
      if (member != sessionStore?.Current.MemberBinding || community != communityIdOrSlug) return false;
      // A reload may have read before the POST committed. Refresh only the still-open route.
      if (SelectedSection != CommunityDetailSurfaceSection.Modmail || modmailThreadSurfaceId != route) return true;
      isCurrentSection = CaptureSectionContext();
      revision = Volatile.Read(ref communityListRevision);
    }
    await RefreshModmailAsync(read, cancellationToken).ConfigureAwait(true);
    return true;
  }

  private async Task<bool> IsModmailResolvedAsync(string id, CancellationToken cancellationToken)
  {
    try
    {
      var thread = await service.FetchModmailThreadAsync(communityIdOrSlug, id, cancellationToken).ConfigureAwait(true);
      return thread?.ResolvedAt is not null;
    }
    catch (Exception ex) when (IsModmailFailure(ex))
    {
      return false;
    }
  }

  private async Task RefreshModmailAsync(ModmailRead read, CancellationToken cancellationToken)
  {
    PendingModmailRefresh = null;
    State = LoadState.Loading;
    try
    {
      if (!read.InboxOnly)
      {
        var response = await service.FetchModmailMessagesAsync(
            communityIdOrSlug, read.Id, true, cancellationToken).ConfigureAwait(true);
        if (!read.IsCurrent()) return;
        if (read.Route == read.Id && SelectedSection == CommunityDetailSurfaceSection.Modmail)
        {
          Interlocked.Increment(ref communityListPageRequestId);
          isLoadingMoreCommunityList = false;
          CommunityListPaginationErrorMessage = null;
          modmailThreadSurfaceId = read.Id;
          ApplyModmailMessages(response);
        }
        else if (read.Route is null && SelectedSection == CommunityDetailSurfaceSection.Modmail)
        {
          read = read with { InboxOnly = true };
        }
      }
      if (read.InboxOnly && SelectedSection == CommunityDetailSurfaceSection.Modmail)
      {
        await TryLoadRouteSpecificModerationSurfaceAsync(cancellationToken).ConfigureAwait(true);
      }
    }
    catch (Exception ex) when (IsModmailFailure(ex))
    {
      if (!read.IsCurrent()) return;
      PendingModmailRefresh = read;
    }
    if (read.IsCurrent()) CompleteLoad();
  }

  private static bool IsModmailFailure(Exception ex) =>
      ex is HttpRequestException or OperationCanceledException or InvalidOperationException or JsonException or NotSupportedException;
}
