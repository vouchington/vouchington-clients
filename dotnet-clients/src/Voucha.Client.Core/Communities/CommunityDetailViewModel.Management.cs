using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  public IReadOnlyList<CommunityApplicationRow> ApplicationRows { get; private set; } = [];
  public IReadOnlyList<CommunityInviteRow> InviteRows { get; private set; } = [];
  public IReadOnlyList<CommunityBanRow> BanRows { get; private set; } = [];
  public IReadOnlyList<CommunityRestrictionRow> RestrictionRows { get; private set; } = [];
  public IReadOnlyList<CommunityModerationRow> ModerationRows { get; private set; } = [];
  public IReadOnlyList<CommunityAiAgent> AiAgents { get; private set; } = [];
  public IReadOnlyList<CommunityAgentPrompt> AgentPrompts { get; private set; } = [];
  public CommunityMemberVacation? ModeratorVacation { get; private set; }
  public bool SuppressCommunityDigestsWhileOnVacation { get; private set; }

  public async Task LoadApplicationsAsync(CancellationToken cancellationToken = default)
  {
    var isCurrent = CaptureSectionContext();
    var response = await service.FetchApplicationsPageAsync(communityIdOrSlug, null, 20, cancellationToken).ConfigureAwait(true);
    if (!isCurrent()) return;
    ApplicationRows = response.Results
        .Select(reference => reference.Id)
        .Where(id => id is not null && response.CommunityApplicationSummaries.ContainsKey(id))
        .Select(id => CommunityApplicationRow.FromApplication(response.CommunityApplicationSummaries[id!], response.Users, localization))
        .ToArray();
    OnPropertyChanged(nameof(ApplicationRows));
    SetCommunityContinuation(response.PageInfo.EndCursor);
  }

  public async Task LoadInvitesAsync(CancellationToken cancellationToken = default)
  {
    var isCurrent = CaptureSectionContext();
    var response = await service.FetchInvitesPageAsync(communityIdOrSlug, null, 20, cancellationToken).ConfigureAwait(true);
    if (!isCurrent()) return;
    InviteRows = response.Results
        .Select(reference => reference.Id)
        .Where(id => id is not null && response.CommunityInvites.ContainsKey(id))
        .Select(id => CommunityInviteRow.FromInvite(response.CommunityInvites[id!], response.Users, localization))
        .ToArray();
    OnPropertyChanged(nameof(InviteRows));
    SetCommunityContinuation(response.PageInfo.EndCursor);
  }

  public Task LoadBansAsync(CancellationToken cancellationToken = default) =>
      LoadBanHistoryAsync(cancellationToken);

  public async Task LoadModerationQueueAsync(CancellationToken cancellationToken = default)
  {
    var community = communityIdOrSlug;
    var revision = Volatile.Read(ref communityContextRevision);
    var reportSession = Volatile.Read(ref agentPromptSessionRevision);
    var response = await service.FetchModerationQueuePageAsync(community, null, 20, cancellationToken).ConfigureAwait(true);
    if (!string.Equals(communityIdOrSlug, community, StringComparison.Ordinal) ||
        revision != Volatile.Read(ref communityContextRevision)) return;
    if (!AcceptsAgentPromptSession(reportSession)) return;
    ModerationRows = response.Entries.Select(QueueRow).ToArray();
    OnPropertyChanged(nameof(ModerationRows));
    OnPropertyChanged(nameof(ModerationActionRows));
    SetCommunityContinuation(response.PageInfo.EndCursor);
  }

  public async Task LoadModeratorVacationAsync(CancellationToken cancellationToken = default)
  {
    var isCurrent = CaptureSectionContext();
    var response = await service.FetchModeratorVacationAsync(communityIdOrSlug, cancellationToken).ConfigureAwait(true);
    if (!isCurrent()) return;
    ModeratorVacation = response.Vacation;
    SuppressCommunityDigestsWhileOnVacation = response.SuppressCommunityDigestsWhileOnVacation;
    OnPropertyChanged(nameof(ModeratorVacation));
    OnPropertyChanged(nameof(SuppressCommunityDigestsWhileOnVacation));
  }

  public async Task LoadAiAgentsAsync(CancellationToken cancellationToken = default)
  {
    var isCurrent = CaptureSectionContext();
    var response = await service.FetchAiAgentsAsync(communityIdOrSlug, cancellationToken).ConfigureAwait(true);
    if (!isCurrent()) return;
    AiAgents = response.CommunityAiAgents;
    OnPropertyChanged(nameof(AiAgents));
  }

}
