using Voucha.Client.Core.Api;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  public Task<bool> AddListItemAsync(CommunityListItemRequest request, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(
          () => service.AddListItemAsync(communityIdOrSlug, request, cancellationToken),
          cancellationToken,
          addingFeed: request is { RssFeedId: not null });

  public Task<bool> RemoveListItemAsync(string itemType, string itemId, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(() => service.RemoveListItemAsync(communityIdOrSlug, itemType, itemId, cancellationToken), cancellationToken);

  public Task<bool> UpdateMemberRoleAsync(string userId, string role, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(() => service.UpdateMemberRoleAsync(communityIdOrSlug, userId, role, cancellationToken), cancellationToken);

  public Task<bool> RemoveMemberAsync(string userId, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(() => service.RemoveMemberAsync(communityIdOrSlug, userId, cancellationToken), cancellationToken);

  public Task<bool> TransferOwnershipAsync(string userId, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(() => service.TransferOwnershipAsync(communityIdOrSlug, userId, cancellationToken), cancellationToken);

  public Task<bool> ReviewApplicationAsync(string applicationId, string status, string? reason = null, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(
          () => service.ReviewApplicationAsync(communityIdOrSlug, applicationId, new UpdateCommunityPostReviewRequest(status, reason), cancellationToken),
          cancellationToken);

  public Task<bool> RevokeInviteAsync(string inviteId, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(() => service.RevokeInviteAsync(communityIdOrSlug, inviteId, cancellationToken), cancellationToken);

  public Task<bool> UpdatePinnedPostsAsync(IReadOnlyList<string> postIds, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(() => service.UpdatePinnedPostsAsync(communityIdOrSlug, new CommunityPinnedPostsUpdateRequest(postIds), cancellationToken), cancellationToken);

  public Task<bool> BanAsync(string userId, string? reason = null, DateTimeOffset? expiresAt = null, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(() => service.BanAsync(communityIdOrSlug, new BanCommunityMemberRequest(userId, reason, expiresAt), cancellationToken), cancellationToken);

  public Task<bool> ActivateRestrictionsAsync(
      IReadOnlyList<string> restrictionTypes,
      DateTimeOffset? expiresAt = null,
      string? reason = null,
      CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(
          () => service.ActivateRestrictionsAsync(communityIdOrSlug, new ActivateCommunityRestrictionsRequest(restrictionTypes, expiresAt, reason), cancellationToken),
          cancellationToken);

  public Task<bool> LiftRestrictionAsync(string restrictionId, CancellationToken cancellationToken = default) =>
      CanLiftRestrictions
          ? MutateAndReloadSectionAsync(() => service.LiftRestrictionAsync(communityIdOrSlug, restrictionId, cancellationToken), cancellationToken)
          : Task.FromResult(false);

  public Task<bool> SetModeratorVacationAsync(DateTimeOffset? endsAt = null, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(() => service.SetModeratorVacationAsync(communityIdOrSlug, endsAt, cancellationToken), cancellationToken);

  public Task<bool> SetSuppressCommunityDigestsWhileOnVacationAsync(bool suppress, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(
          () => service.SetSuppressCommunityDigestsWhileOnVacationAsync(communityIdOrSlug, suppress, cancellationToken),
          cancellationToken);

  public Task<bool> ClearModeratorVacationAsync(CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(() => service.ClearModeratorVacationAsync(communityIdOrSlug, cancellationToken), cancellationToken);

  public Task<bool> ClaimModerationReportAsync(string reportId, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(() => service.ClaimModerationReportAsync(communityIdOrSlug, reportId, cancellationToken), cancellationToken);

  public Task<bool> ReleaseModerationReportAsync(string reportId, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(() => service.ReleaseModerationReportAsync(communityIdOrSlug, reportId, cancellationToken), cancellationToken);

  /// <summary>Sends the version on the row the moderator read. Without one nothing is sent.</summary>
  public Task<bool> ApprovePostAsync(string postId, string? reviewVersion, CancellationToken cancellationToken = default) =>
      string.IsNullOrEmpty(reviewVersion)
          ? Task.FromResult(false)
          : ReviewPostAsync(postId, ReviewCommunityPostRequest.Approve(reviewVersion), cancellationToken);

  /// <summary>The server's limit on a warning reason and a community moderator's rejection reason, in UTF-16 units after trimming.</summary>
  public const int ModerationReasonMaximumLength = 1000;

  public static bool FitsModerationReason(string? reason) =>
      (reason?.Trim().Length ?? 0) <= ModerationReasonMaximumLength;

  public Task<bool> RejectPostAsync(string postId, CommunityPostRejection rejection, CancellationToken cancellationToken = default) =>
      ReviewPostAsync(postId, ReviewCommunityPostRequest.Reject(rejection), cancellationToken);

  private async Task<bool> MutateAndReloadSectionAsync(
      Func<Task> mutation,
      CancellationToken cancellationToken,
      Func<CancellationToken, Task>? reload = null,
      bool addingFeed = false)
  {
    if (IsLoading || string.IsNullOrWhiteSpace(communityIdOrSlug) ||
        (SelectedSection == CommunityDetailSurfaceSection.AgentPrompts && (isCreatingAgentPrompt || isWritingAgentPrompt || isLoadingAgentPrompts)))
    {
      return false;
    }

    BeginMutation();
    try
    {
      await mutation().ConfigureAwait(true);
      addingFeed = false;
      if (reload is null)
      {
        await LoadSelectedSectionAsync(cancellationToken).ConfigureAwait(true);
      }
      else
      {
        await reload(cancellationToken).ConfigureAwait(true);
      }
      CompleteLoad();
      return !HasError;
    }
    catch (OperationCanceledException)
    {
      State = LoadState.Idle;
      return false;
    }
    catch (VouchaApiException ex) when (addingFeed && ex.StatusCode == System.Net.HttpStatusCode.UnprocessableEntity &&
        ex.ErrorCode == "community_list_feed_limit_reached" && ex.ErrorLimit > 0)
    {
      feedLimit = ex.ErrorLimit;
      OnPropertyChanged(nameof(ErrorMessage));
      State = LoadState.Error;
      return false;
    }
    catch (Exception ex) when (HandleLoadException(ex))
    {
      return false;
    }
  }
}
