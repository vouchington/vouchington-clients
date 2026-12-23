using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityAccountNamesTests
{
  // One account per case: a username, no name at all, and no entry in `users` (deleted).
  private static readonly string[] Accounts = ["user-named", "user-unnamed", "user-deleted"];

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task MembersAreNamedOnTheFirstAndLaterPages(bool onLaterPage)
  {
    var viewModel = await LoadAsync(
        CommunityDetailSurfaceSection.Members, Members, onLaterPage);

    Assert.Equal(["testuser", "Unknown user", "Unknown user"], viewModel.Members.Select(row => row.DisplayName));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task BansAreNamedOnTheFirstAndLaterPages(bool onLaterPage)
  {
    var viewModel = await LoadAsync(CommunityDetailSurfaceSection.Bans, Bans, onLaterPage);

    string[] expected = ["testuser", "Deleted user", "Deleted user"];
    Assert.Equal(expected, viewModel.Moderation.Select(row => row.Title));
    Assert.Equal(expected, viewModel.BanRows.Select(row => row.UserLabel));
    // The ban actions still act on the account.
    Assert.Equal(Accounts, viewModel.BanRows.Select(row => row.UserId));
  }

  [Fact]
  public async Task BanPickerTellsApartBansWithTheSameName()
  {
    string[] accounts = ["user-named", "user-named", "user-deleted", "user-deleted-too"];
    var viewModel = await LoadAsync(CommunityDetailSurfaceSection.Bans, _ => Bans(accounts), false);

    var rows = viewModel.BanRows;
    Assert.Equal(
        ["testuser", "testuser", "Deleted user", "Deleted user"], rows.Select(row => row.UserLabel));
    Assert.Equal(rows.Select(row => $"{row.UserLabel} · {row.Id}"), rows.Select(row => row.PickerLabel));
    Assert.Equal(rows.Count, rows.Select(row => row.PickerLabel).Distinct().Count());
    Assert.All(rows, row => Assert.All(accounts, account => Assert.DoesNotContain(account, row.PickerLabel)));
  }

  [Fact]
  public async Task LiftAllConfirmationTellsApartAccountsWithTheSameName()
  {
    string[] accounts = ["user-deleted", "user-deleted-too"];
    var viewModel = await LoadAsync(CommunityDetailSurfaceSection.Bans, _ => Bans(accounts), false);

    var rows = viewModel.BanRows;
    Assert.Equal(["Deleted user", "Deleted user"], rows.Select(row => row.UserLabel));
    Assert.Equal(
        ["Deleted user · user-deleted", "Deleted user · user-deleted-too"],
        rows.Select(row => row.LiftAllAccountLabel));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ModlogNamesActorsAndTargetsOnTheFirstAndLaterPages(bool onLaterPage)
  {
    var viewModel = await LoadAsync(CommunityDetailSurfaceSection.Modlog, Modlog, onLaterPage);

    string[] expected = ["testuser", "Deleted user", "Deleted user"];
    Assert.Equal(expected, viewModel.Moderation.Select(row => row.Subtitle));
    Assert.Equal(expected, viewModel.Moderation.Select(row => row.Detail));
  }

  private static string Members(IReadOnlyList<string> accounts) => Page(
      "web.communities.members.default",
      "community_members",
      "community-member-1",
      accounts);

  private static string Bans(IReadOnlyList<string> accounts) => Page(
      "native.communities.bans.active.default",
      "community_bans",
      "00000000-0000-7000-8000-000000000901",
      accounts);

  private static string Modlog(IReadOnlyList<string> accounts) => Page(
      "web.communities.modlog.default",
      "moderator_actions",
      "modlog-1",
      accounts,
      "actor_user_id",
      "target_user_id");

  /// <summary>Repeats the fixture's one entry for each account and keeps only the sideloads a server would send.</summary>
  private static string Page(
      string fixtureId,
      string collection,
      string entryId,
      IReadOnlyList<string> accounts,
      params string[] accountFields)
  {
    var page = JsonNode.Parse(ApiFixtureLoader.LoadResponse(fixtureId))!;
    var template = page[collection]![entryId]!.ToJsonString();
    var user = page["users"]!.AsObject().First().Value!.ToJsonString();
    var entries = new JsonObject();
    var results = new JsonArray();
    var users = new JsonObject();
    foreach (var account in accounts)
    {
      var entry = JsonNode.Parse(template)!;
      var id = Guid.NewGuid().ToString("D");
      entry["id"] = id;
      foreach (var field in accountFields.DefaultIfEmpty("user_id")) entry[field] = account;
      entries[id] = entry;
      results.Add(new JsonObject { ["id"] = id });
      if (account.StartsWith("user-deleted", StringComparison.Ordinal)) continue;
      var sideload = JsonNode.Parse(user)!;
      sideload["id"] = account;
      sideload["username"] = account == "user-named" ? "testuser" : null;
      sideload["name"] = null;
      users[account] = sideload;
    }

    page[collection] = entries;
    page["results"] = results;
    page["users"] = users;
    return page.ToJsonString();
  }

  private static async Task<CommunityDetailViewModel> LoadAsync(
      CommunityDetailSurfaceSection section,
      Func<IReadOnlyList<string>, string> page,
      bool onLaterPage)
  {
    var first = JsonNode.Parse(page(onLaterPage ? Accounts[..1] : Accounts))!;
    first["page_info"]!["has_next_page"] = onLaterPage;
    first["page_info"]!["end_cursor"] = onLaterPage ? "later" : null;
    var isMembers = section == CommunityDetailSurfaceSection.Members;
    List<RecordedResponse> responses =
    [
      new(ApiFixtureLoader.LoadResponse("web.communities.show.default")),
      new(isMembers ? first.ToJsonString() : ApiFixtureLoader.LoadResponse("web.communities.members.default")),
      new(ApiFixtureLoader.LoadResponse("web.communities.posts.default")),
      new(ApiFixtureLoader.LoadResponse("web.communities.list-items.counts.default")),
    ];
    if (!isMembers) responses.Add(new(first.ToJsonString()));
    if (onLaterPage) responses.Add(new(page(Accounts[1..])));
    var service = new ApiCommunitiesService(new VouchaApiClient(
        new HttpClient(new RecordingHandler([.. responses])) { BaseAddress = new Uri("https://api.test") }));
    var viewModel = new CommunityDetailViewModel(service);
    await viewModel.LoadSurfaceAsync("community-1", section, TestContext.Current.CancellationToken);
    if (onLaterPage) await viewModel.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);
    return viewModel;
  }
}
