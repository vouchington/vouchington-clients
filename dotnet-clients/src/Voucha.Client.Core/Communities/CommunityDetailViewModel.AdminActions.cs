using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  private const int ModerationResultsPageLimit = 100;
  private long moderationResultsRequestRevision;

  public Task LoadSavedRepliesAsync(CancellationToken cancellationToken = default) =>
      LoadSavedRepliesCoreAsync(cancellationToken);

  public Task LoadAutomodRecentActionsAsync(
      string? after = null,
      int? limit = 25,
      string? window = null,
      string? source = null,
      CancellationToken cancellationToken = default) =>
      LoadAutomodRecentActionsCoreAsync(after, limit, window, source, cancellationToken);

  public async Task<CommunityModerationResultsResponse?> LoadModerationResultsAsync(
      string postId,
      CancellationToken cancellationToken = default)
  {
    if (string.IsNullOrWhiteSpace(postId))
    {
      return null;
    }

    var requestRevision = Interlocked.Increment(ref moderationResultsRequestRevision);
    var requestContextRevision = Volatile.Read(ref communityContextRevision);
    bool IsCurrent() =>
        !cancellationToken.IsCancellationRequested &&
        requestRevision == Volatile.Read(ref moderationResultsRequestRevision) &&
        requestContextRevision == Volatile.Read(ref communityContextRevision);

    var response = await FetchAllModerationResultPagesAsync(postId, IsCurrent, cancellationToken).ConfigureAwait(true);
    if (response is null)
    {
      return null;
    }

    Moderation = [
      Summary(
          "community-agent-moderations",
          UiText.Localized(UiMessageKey.NativeDotnetCsharpCommunitiesCommunityAgentModerations),
          UiText.Verbatim(localization.FormatNumber(response.Results.Count))),
      Summary(
          "platform-moderation",
          UiText.Localized(UiMessageKey.NativeModerationSummaryTitle),
          PlatformModerationStatusText(response.PlatformModeration)),
    ];
    OnPropertyChanged(nameof(Moderation));
    return response;
  }

  // Follows every page so the count is the full total, never the default page size. Returns null
  // when the load went stale; throws when the cursor chain cannot be followed.
  private async Task<CommunityModerationResultsResponse?> FetchAllModerationResultPagesAsync(
      string postId,
      Func<bool> isCurrent,
      CancellationToken cancellationToken)
  {
    List<CommunityAgentModerationSummary> results = [];
    HashSet<string> seenCursors = new(StringComparer.Ordinal);
    string? after = null;
    while (true)
    {
      var page = await service.FetchModerationResultsAsync(
          communityIdOrSlug, postId, after, ModerationResultsPageLimit, cancellationToken).ConfigureAwait(true);
      if (!isCurrent())
      {
        return null;
      }

      results.AddRange(page.Results);
      if (!page.PageInfo.HasNextPage)
      {
        return page with { Results = results };
      }

      if (page.PageInfo.EndCursor is not { } cursor || !seenCursors.Add(cursor))
      {
        throw new InvalidOperationException("Moderation results pagination did not provide a usable next cursor.");
      }

      after = cursor;
    }
  }

  private static UiText PlatformModerationStatusText(CommunityPlatformModeration moderation) =>
      moderation.Status switch
      {
        AdminReviewQueueClearanceStatus.Approved => UiText.Localized(UiMessageKey.NativeDotnetModerationApproved),
        AdminReviewQueueClearanceStatus.InReview => UiText.Localized(UiMessageKey.NativeDotnetModerationInReview),
        AdminReviewQueueClearanceStatus.Pending => UiText.Localized(UiMessageKey.NativeDotnetModerationPending),
        AdminReviewQueueClearanceStatus.Rejected => UiText.Localized(UiMessageKey.NativeDotnetModerationRejected),
        _ => UiText.Localized(UiMessageKey.NativeModerationSummaryDispositionIncomplete),
      };

  public Task<bool> UpdatePostTypeSettingsAsync(
      bool? allowReviewPosts = null,
      bool? allowExperiencePosts = null,
      CancellationToken cancellationToken = default) =>
      MutateAndApplyAsync(
          () => service.UpdatePostTypeSettingsAsync(
              communityIdOrSlug,
              new UpdateCommunityPostTypeSettingsRequest(allowReviewPosts, allowExperiencePosts),
              cancellationToken),
          cancellationToken);

  public Task<bool> IssueWarningAsync(
      string userId,
      string reason,
      string? publicMessage = null,
      string? reportId = null,
      bool? resolveReport = null,
      CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(
          () => service.IssueWarningAsync(
              communityIdOrSlug,
              new IssueCommunityWarningRequest(userId, reason, publicMessage, reportId, resolveReport),
              cancellationToken),
          cancellationToken);

  public Task<bool> ResolveModerationReportAsync(
      string reportId,
      string status,
      CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(
          () => service.ResolveModerationReportAsync(communityIdOrSlug, reportId, status, cancellationToken),
          cancellationToken,
          _ =>
          {
            TombstoneResolvedReport(reportId);
            return Task.CompletedTask;
          });

  public Task<bool> ConfirmBanEvasionAsync(string userId, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(() => service.ConfirmBanEvasionAsync(communityIdOrSlug, userId, cancellationToken), cancellationToken);

  public Task<bool> DismissBanEvasionAsync(string userId, CancellationToken cancellationToken = default) =>
      MutateAndReloadSectionAsync(() => service.DismissBanEvasionAsync(communityIdOrSlug, userId, cancellationToken), cancellationToken);
}
