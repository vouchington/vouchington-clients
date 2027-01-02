namespace Voucha.Client.Core.Profiles;

public sealed partial class ProfileViewModel
{
  private string? currentViewerUserId;
  private string? currentViewerUsername;
  private bool currentViewerIsStaff;
  private bool currentViewerCanCastPublicVotes = true;
  private bool currentViewerCanCreateUserTagVotes = true;

  public void SetCurrentViewer(
      string? userId,
      string? username,
      bool canCastPublicVotes = true,
      bool? canCreateUserTagVotes = null,
      bool isStaffViewer = false)
  {
    if (IsSharesScope && sharesActor is not null &&
        (sharesActor.MemberBinding != sharesSession?.Current.MemberBinding || currentViewerIsStaff != isStaffViewer))
    {
      Interlocked.Increment(ref collectionLoadVersion);
      ClearCollectionRows();
    }
    if (!string.Equals(currentViewerUserId, userId, StringComparison.Ordinal))
    {
      publicScopeRequest++;
      if (IsSharesScope && sharesActor is not null) ClearCollectionRows();
      Interlocked.Increment(ref collectionLoadVersion);
      NextHistoryLoadVersion();
      IsMutedUser = false;
      IsBlockedUser = false;
      IsFollowingUser = false;
      PositiveSignalsFromFollowingCount = 0;
      NegativeSignalsFromFollowingCount = 0;
      UserTrustChoice = null;
      if (userMetrics is not null)
      {
        userMetrics = userMetrics with
        {
          PrivateCount = null,
          PrivateCountCapped = null,
          ListsVisible = new Dictionary<string, bool>(),
        };
        BuildScopeTabs();
      }
    }
    currentViewerUserId = userId;
    NotifyPrivateMetrics();
    currentViewerUsername = username;
    currentViewerIsStaff = isStaffViewer;
    currentViewerCanCastPublicVotes = canCastPublicVotes;
    currentViewerCanCreateUserTagVotes = canCreateUserTagVotes ?? canCastPublicVotes;
    HistoryItems = HistoryItems.Select(row => row with
    {
      ViewerId = userId,
      IsStaffViewer = isStaffViewer,
    }).ToArray();
    TopicItems = TopicItems.Select(row => row with { IsStaffViewer = isStaffViewer }).ToArray();
    SourceItems = SourceItems.Select(row => row with { IsStaffViewer = isStaffViewer }).ToArray();
    CommunityItems = CommunityItems.Select(row => row with { IsStaffViewer = isStaffViewer }).ToArray();
    RefreshProfileActionEligibility();
    OnPropertyChanged(nameof(CanVoteUserTrust));
    OnPropertyChanged(nameof(CanCreateUserTrustVote));
    OnPropertyChanged(nameof(CanClearUserTrustVote));
    OnPropertyChanged(nameof(CanCreateUserTagVotes));
    OnPropertyChanged(nameof(CanClearUserTagVotes));
  }

  private void RefreshProfileActionEligibility()
  {
    var isSignedIn = !string.IsNullOrWhiteSpace(currentViewerUserId);
    var isSelf = string.Equals(User?.Id, currentViewerUserId, StringComparison.Ordinal) ||
        (!string.IsNullOrWhiteSpace(User?.Username) &&
          string.Equals(User?.Username, currentViewerUsername, StringComparison.OrdinalIgnoreCase));
    CanActOnUser = !CanEdit && isSignedIn && !string.IsNullOrEmpty(User?.Id) && !isSelf;
    CanShowFollowAction = !CanEdit && !string.IsNullOrEmpty(User?.Id) && !isSelf;
    OnPropertyChanged(nameof(CanShowFollowAction));
    RefreshFollowActionProperties();
    OnPropertyChanged(nameof(IsSignedInViewer));
  }
}
