using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Friends;

public sealed partial class FriendsViewModel
{
  private void AcceptFriendsPage(FriendsTabPage page, IReadOnlyList<FriendRow>? previous = null)
  {
    // An accepted response can withdraw an avatar shared by both tabs, even during a follow.
    var incoming = page.Rows.GroupBy(row => row.Id).ToDictionary(group => group.Key, group => group.Last());
    var other = SelectedTab == FriendsTab.Following ? FriendsTab.Followers : FriendsTab.Following;
    if (tabCache.TryGetValue(other, out var cached))
    {
      var refreshed = cached.Rows.Select(row => incoming.TryGetValue(row.Id, out var latest)
          ? latest with { IsFollowing = row.IsFollowing, Localization = localization }
          : row);
      tabCache[other] = cached.WithRows(refreshed.ToArray());
    }
    foreach (var (id, row) in incoming)
    {
      if (localFollowRows.ContainsKey(id)) localFollowRows[id] = row;
    }
    var rows = (previous ?? []).Concat(page.Rows).GroupBy(row => row.Id).Select(group => group.Last());
    ApplyTabCache(SelectedTab, page.WithRows(rows.ToArray()));
  }

  private Task<FriendsTabPage> LoadTabPageAsync(
      FriendsTab tab,
      string userId,
      string? after,
      CancellationToken cancellationToken) =>
      tab == FriendsTab.Following
          ? LoadFollowingPageAsync(userId, after, cancellationToken)
          : LoadFollowersPageAsync(userId, after, cancellationToken);

  private async Task<FriendsTabPage> LoadFollowingPageAsync(
      string userId,
      string? after,
      CancellationToken cancellationToken)
  {
    var page = await friendsService
        .FetchFollowingAsync(userId, after, cancellationToken)
        .ConfigureAwait(true);
    return ToTabPage(page, MapRows(page.Results, forceFollowing: true));
  }

  private async Task<FriendsTabPage> LoadFollowersPageAsync(
      string userId,
      string? after,
      CancellationToken cancellationToken)
  {
    var page = await friendsService
        .FetchFollowersAsync(userId, after: after, cancellationToken: cancellationToken)
        .ConfigureAwait(true);
    return ToTabPage(page, MapFollowerRows(page.Results));
  }

  private static FriendsTabPage ToTabPage<TPage>(TPage page, IReadOnlyList<FriendRow> rows)
      where TPage : IPageOfUsers
  =>
      new(
          rows,
          page.PageInfo.EndCursor,
          page.PageInfo.HasMorePages);
}
