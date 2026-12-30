using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;
namespace Voucha.Client.Core.Communities;

public enum CommunityDetailSurfaceSection
{
  Overview,
  Members,
  Posts,
  News,
  Lists,
  Settings,
  PinnedPosts,
  Applications,
  Invites,
  Modlog,
  Modmail,
  ModerationAnalytics,
  Bans,
  Restrictions,
  ModeratorVacation,
  AiAgents,
  AgentPrompts,
  Moderation,
}
public sealed partial class CommunityDetailViewModel
{
  private IReadOnlyList<CommunitySummaryRow> news = [];
  private IReadOnlyList<CommunitySummaryRow> pinnedPosts = [];
  private IReadOnlyList<CommunitySummaryRow> applications = [];
  private IReadOnlyList<CommunitySummaryRow> invites = [];
  private IReadOnlyList<CommunitySummaryRow> moderation = [];
  private CommunityDetailSurfaceSection selectedSection = CommunityDetailSurfaceSection.Overview;
  private string moderationTransparencyRange = Voucha.Client.Core.Moderation.ModerationTransparencyRange.Default;

  public IReadOnlyList<CommunitySummaryRow> News
  {
    get => news;
    private set => SetProperty(ref news, value);
  }

  public IReadOnlyList<CommunitySummaryRow> PinnedPosts
  {
    get => pinnedPosts;
    private set => SetProperty(ref pinnedPosts, value);
  }

  public IReadOnlyList<CommunitySummaryRow> Applications
  {
    get => applications;
    private set => SetProperty(ref applications, value);
  }

  public IReadOnlyList<CommunitySummaryRow> Invites
  {
    get => invites;
    private set => SetProperty(ref invites, value);
  }

  public IReadOnlyList<CommunitySummaryRow> Moderation
  {
    get => moderation;
    private set => SetProperty(ref moderation, value);
  }

  public CommunityDetailSurfaceSection SelectedSection
  {
    get => selectedSection;
    private set
    {
      if (selectedSection != value && selectedSection == CommunityDetailSurfaceSection.AgentPrompts)
      {
        DismissClassifierSlot();
        ReleaseAgentPromptMutationState();
      }
      if (selectedSection != value && selectedSection == CommunityDetailSurfaceSection.Moderation)
        ClearReportRows();
      if (SetProperty(ref selectedSection, value))
      {
        Interlocked.Increment(ref communityContextRevision);
        InvalidateCommunityListRequests();
        InvalidatePendingReportRequests();
      }
    }
  }

  public string ModerationTransparencyRange
  {
    get => moderationTransparencyRange;
    private set => SetProperty(ref moderationTransparencyRange, value);
  }

  public void SetModerationTransparencyRange(string? range) =>
      ModerationTransparencyRange = Voucha.Client.Core.Moderation.ModerationTransparencyRange.ParseOrDefault(range);

  public async Task SelectModerationTransparencyRangeAsync(
      string range,
      CancellationToken cancellationToken = default)
  {
    SetModerationTransparencyRange(range);
    if (SelectedSection == CommunityDetailSurfaceSection.ModerationAnalytics)
    {
      await LoadSelectedSectionAsync(cancellationToken).ConfigureAwait(true);
    }
  }

  public async Task LoadSurfaceAsync(
      string idOrSlug,
      CommunityDetailSurfaceSection section = CommunityDetailSurfaceSection.Overview,
      CancellationToken cancellationToken = default)
  {
    InvalidateCommunityListRequests();
    if (!string.Equals(communityIdOrSlug, idOrSlug, StringComparison.Ordinal))
      ResetRestrictions(CommunityRestrictionStatus.Active);
    SelectedSection = section;
    // History rows carry titles for one viewer, so a reload never keeps them.
    if (section == CommunityDetailSurfaceSection.Modlog)
    {
      Moderation = [];
      SetCommunityContinuation(null);
    }
    if (!await LoadDetailAsync(idOrSlug, cancellationToken).ConfigureAwait(true)) return;
    await LoadSelectedSectionAsync(cancellationToken).ConfigureAwait(true);
  }

  public async Task SelectSectionAsync(
      CommunityDetailSurfaceSection section,
      CancellationToken cancellationToken = default)
  {
    SelectedSection = section;
    await LoadSelectedSectionAsync(cancellationToken).ConfigureAwait(true);
  }

  public async Task LoadSelectedSectionAsync(CancellationToken cancellationToken = default)
  {
    if (string.IsNullOrWhiteSpace(communityIdOrSlug))
    {
      return;
    }

    var isCurrent = CaptureSectionContext();
    try
    {
      if (await TryLoadRouteSpecificModerationSurfaceAsync(cancellationToken).ConfigureAwait(true))
      {
        return;
      }
      if (await TryLoadAdministrativeSurfaceAsync(cancellationToken).ConfigureAwait(true))
      {
        return;
      }

      switch (SelectedSection)
      {
        case CommunityDetailSurfaceSection.News:
          await LoadInitialNewsAsync(cancellationToken).ConfigureAwait(true);
          break;
        case CommunityDetailSurfaceSection.PinnedPosts:
          var pinned = await service.FetchPinnedPostsAsync(communityIdOrSlug, cancellationToken).ConfigureAwait(true);
          if (!isCurrent()) break;
          PinnedPosts = pinned.PinnedPosts
              .Select(post => Summary(
                  post.PostId,
                  UiText.Verbatim(post.PostId),
                  UiText.Localized(UiMessageKey.NativeDotnetCsharpCommunitiesPinnedPost),
                  UiText.Localized(
                      UiMessageKey.NativeDotnetCsharpCommunitiesOrder,
                      ("value", post.OrderIndex))))
              .ToArray();
          break;
        case CommunityDetailSurfaceSection.Applications:
          await LoadApplicationsAsync(cancellationToken).ConfigureAwait(true);
          Applications = ApplicationRows
              .Select(row => Summary(
                  row.Id,
                  row.ApplicantText,
                  UiText.Verbatim(row.Status),
                  Verbatim(row.Message)))
              .ToArray();
          break;
        case CommunityDetailSurfaceSection.Invites:
          await LoadInvitesAsync(cancellationToken).ConfigureAwait(true);
          Invites = InviteRows.Select(InviteSummary).ToArray();
          break;
        case CommunityDetailSurfaceSection.Settings:
          await LoadSavedRepliesAsync(cancellationToken).ConfigureAwait(true);
          break;
        default:
          break;
      }
    }
    catch (OperationCanceledException)
    {
      if (isCurrent()) State = LoadState.Idle;
    }
    catch (Exception ex) when (!isCurrent() || HandleLoadException(ex))
    {
    }
  }
}
