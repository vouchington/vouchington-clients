using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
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
    InvalidateCommunityListRequests();
    SelectedSection = CommunityDetailSurfaceSection.Modmail;
    await LoadAsync(idOrSlug, cancellationToken).ConfigureAwait(true);
    if (State != LoadState.Loaded)
    {
      return;
    }

    try
    {
      var response = await service.FetchModmailMessagesAsync(idOrSlug, threadId, cancellationToken).ConfigureAwait(true);
      modmailThreadSurfaceId = threadId;
      communityListEndCursor = response.PageInfo.EndCursor;
      Moderation = response.Results
          .Select(message => Summary(
              message.Id,
              string.IsNullOrWhiteSpace(message.SenderUsername)
                  ? UiText.Localized(UiMessageKey.NativeDotnetCsharpCommunitiesMessage)
                  : UiText.Verbatim($"@{message.SenderUsername}"),
              UiText.Localized(UiMessageKey.NativeDotnetCsharpCommunitiesModmail),
              UiText.Verbatim(message.BodyText)))
          .ToArray();
      await LoadModmailThreadHeaderAsync(idOrSlug, threadId, cancellationToken).ConfigureAwait(true);
    }
    catch (OperationCanceledException)
    {
      State = LoadState.Idle;
    }
    catch (Exception ex) when (HandleLoadException(ex))
    {
    }
  }

  private async Task LoadModmailThreadHeaderAsync(
      string idOrSlug,
      string threadId,
      CancellationToken cancellationToken)
  {
    var revision = Volatile.Read(ref communityListRevision);
    try
    {
      var thread = await service.FetchModmailThreadAsync(idOrSlug, threadId, cancellationToken).ConfigureAwait(true);
      if (thread is null || revision != Volatile.Read(ref communityListRevision)) return;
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
          var response = await service.FetchModlogAsync(communityIdOrSlug, cancellationToken).ConfigureAwait(true);
          SetCommunityContinuation(response.PageInfo.EndCursor);
          Moderation = response.Results
              .Select(reference => reference.Id)
              .Where(id => id is not null && response.ModeratorActions.ContainsKey(id))
              .Select(id =>
              {
                var action = response.ModeratorActions[id!];
                var actor = action.ActorUserId is not null && response.Users is not null && response.Users.TryGetValue(action.ActorUserId, out var user)
                    ? UiText.Verbatim(user.Username ?? user.Name ?? action.ActorUserId)
                    : action.ActorUserId is { } actorId
                        ? UiText.Verbatim(actorId)
                        : UiText.Localized(UiMessageKey.NativeDotnetCsharpCommunitiesModeratorAction);
                var target = action.TargetUserId ?? action.PostId ?? action.ReportId ?? action.CommunityApplicationId ?? action.Id;
                return Summary(
                    action.Id,
                    UiText.Verbatim(action.ActionType),
                    actor,
                    UiText.Verbatim(target));
              })
              .ToArray();
          return true;
        }
      case CommunityDetailSurfaceSection.ModerationAnalytics:
        return await TryLoadModerationAnalyticsSurfaceAsync(cancellationToken).ConfigureAwait(true);
      case CommunityDetailSurfaceSection.Modmail:
        {
          var response = await service.FetchModmailAsync(communityIdOrSlug, cancellationToken).ConfigureAwait(true);
          modmailThreadSurfaceId = null;
          communityListEndCursor = response.PageInfo.EndCursor;
          Moderation = response.Results.Select(ModmailThreadRow).ToArray();
          return true;
        }
      default:
        return false;
    }
  }

}
