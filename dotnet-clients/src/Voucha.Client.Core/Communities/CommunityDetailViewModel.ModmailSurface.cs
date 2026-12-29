using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  // A reply refresh replaces message and inbox rows, but not a reload's detail or header.
  private int modmailRefreshRevision;
  private CommunityModmailThreadHeader? modmailThreadHeader;

  /// <summary>Null until a thread's header loads, and when it cannot be loaded.</summary>
  public CommunityModmailThreadHeader? ModmailThreadHeader
  {
    get => modmailThreadHeader;
    private set => SetProperty(ref modmailThreadHeader, value);
  }

  /// <summary>True on /messages/modmail/, where anyone but the thread's subject is staff.</summary>
  public bool IsMemberModmailRoute { get; set; }

  public async Task LoadModmailThreadSurfaceAsync(
      string idOrSlug,
      string threadId,
      CancellationToken cancellationToken = default)
  {
    var revision = Volatile.Read(ref modmailRefreshRevision);
    InvalidateCommunityListRequests();
    SelectedSection = CommunityDetailSurfaceSection.Modmail;
    if (!await LoadDetailAsync(idOrSlug, cancellationToken).ConfigureAwait(true) || State != LoadState.Loaded)
    {
      return;
    }

    var isCurrentSection = CaptureSectionContext();
    var member = sessionStore?.Current.MemberBinding;
    try
    {
      var response = await LoadOrdinaryModmailMessagesAsync(idOrSlug, threadId, revision, cancellationToken).ConfigureAwait(true);
      if (!isCurrentSection() || member != sessionStore?.Current.MemberBinding || cancellationToken.IsCancellationRequested) return;
      if (response is not null && revision == Volatile.Read(ref modmailRefreshRevision))
      {
        modmailThreadSurfaceId = threadId;
        ApplyModmailMessages(response);
      }
      await LoadModmailThreadHeaderAsync(idOrSlug, threadId, cancellationToken).ConfigureAwait(true);
    }
    catch (OperationCanceledException)
    {
      if (isCurrentSection()) State = LoadState.Idle;
    }
    catch (Exception ex) when (!isCurrentSection() || HandleLoadException(ex))
    {
    }
  }

  private async Task<CommunityModmailMessageListResponse?> LoadOrdinaryModmailMessagesAsync(
      string idOrSlug, string threadId, int revision, CancellationToken cancellationToken)
  {
    try
    {
      return await service.FetchModmailMessagesAsync(idOrSlug, threadId, false, cancellationToken).ConfigureAwait(true);
    }
    catch (Exception ex) when (revision != Volatile.Read(ref modmailRefreshRevision) && IsModmailFailure(ex))
    {
      // The primary read owns messages but this load still owns the thread header.
      return null;
    }
  }

  private void ReplaceModmailCursor(string? cursor)
  {
    Interlocked.Increment(ref communityListPageRequestId);
    isLoadingMoreCommunityList = false;
    CommunityListPaginationErrorMessage = null;
    communityListEndCursor = cursor;
    OnPropertyChanged(nameof(CanLoadMoreCommunityList));
  }

  private void ApplyModmailMessages(CommunityModmailMessageListResponse response)
  {
    ReplaceModmailCursor(response.PageInfo.EndCursor);
    Moderation = response.Results
        .Select(message => Summary(
            message.Id,
            string.IsNullOrWhiteSpace(message.SenderUsername)
                ? UiText.Localized(UiMessageKey.NativeDotnetCsharpCommunitiesMessage)
                : UiText.Verbatim($"@{message.SenderUsername}"),
            UiText.Localized(UiMessageKey.NativeDotnetCsharpCommunitiesModmail),
            UiText.Verbatim(message.BodyText)))
        .ToArray();
  }

  private async Task LoadModmailThreadHeaderAsync(
      string idOrSlug,
      string threadId,
      CancellationToken cancellationToken)
  {
    var revision = Volatile.Read(ref communityListRevision);
    var member = sessionStore?.Current.MemberBinding;
    try
    {
      var thread = await service.FetchModmailThreadAsync(idOrSlug, threadId, cancellationToken).ConfigureAwait(true);
      if (thread is null || revision != Volatile.Read(ref communityListRevision) ||
          member != sessionStore?.Current.MemberBinding || cancellationToken.IsCancellationRequested) return;
      ResolvedModmailId = thread.ResolvedAt is null ? null : threadId;
      var viewerId = sessionStore?.Current.Identity?.Id;
      var isModerator = IsMemberModmailRoute
          ? viewerId is not null && viewerId != thread.SubjectUserId
          : CanViewRawModerationAnalytics;
      ModmailThreadHeader = CommunityModmailNames.Header(thread, isModerator);
    }
    // The messages stay on screen when only the header fails.
    catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException ||
        (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
    {
    }
  }

  private CommunitySummaryRow ModmailThreadRow(CommunityModmailThread thread)
  {
    var subject = CommunityModmailNames.InboxSubject(thread);
    return Summary(
        thread.Id,
        subject.Text,
        UiText.Localized(thread.ResolvedAt is null
            ? UiMessageKey.NativeSwiftRebasedRouteSurfacesOpen
            : UiMessageKey.NativeSwiftModerationAppealsResolved)) with
    {
      Modmail = new(
          subject.ProfilePath,
          CommunityModmailNames.InboxAssignee(thread),
          $"/communities/{communityIdOrSlug}/modmail/{thread.Id}",
          UiText.Localized(UiMessageKey.NativeSwiftRebasedRouteSurfacesThread, ("id", UiText.ProtocolValue(thread.Id))),
          UiText.Localized(UiMessageKey.NativeDotnetCsharpCommunitiesThread, ("id", thread.Id))),
    };
  }

  private async Task<bool> TryLoadRouteSpecificModerationSurfaceAsync(CancellationToken cancellationToken)
  {
    switch (SelectedSection)
    {
      case CommunityDetailSurfaceSection.Modlog:
        {
          var isCurrent = CaptureModlogContext();
          try
          {
            var response = await service.FetchModlogAsync(communityIdOrSlug, cancellationToken).ConfigureAwait(true);
            if (!isCurrent()) return true;
            ReplaceModlogRows(ModlogRows(response).ToArray(), response.PageInfo.EndCursor);
          }
          // A replaced request's failure belongs to nobody on screen.
          catch (Exception ex) when (!isCurrent() && (IsModlogRequestFailure(ex) || ex is InvalidOperationException))
          {
          }
          return true;
        }
      case CommunityDetailSurfaceSection.ModerationAnalytics:
        return await TryLoadModerationAnalyticsSurfaceAsync(cancellationToken).ConfigureAwait(true);
      case CommunityDetailSurfaceSection.Modmail:
        {
          var isCurrent = CaptureSectionContext();
          var revision = Volatile.Read(ref modmailRefreshRevision);
          CommunityModmailThreadListResponse response;
          try
          {
            response = await service.FetchModmailAsync(communityIdOrSlug, cancellationToken).ConfigureAwait(true);
          }
          catch (Exception ex) when (revision != Volatile.Read(ref modmailRefreshRevision) && IsModmailFailure(ex))
          {
            return true;
          }
          if (!isCurrent() || revision != Volatile.Read(ref modmailRefreshRevision)) return true;
          modmailThreadSurfaceId = null;
          ReplaceModmailCursor(response.PageInfo.EndCursor);
          Moderation = response.Results.Select(ModmailThreadRow).ToArray();
          return true;
        }
      default:
        return false;
    }
  }

}
