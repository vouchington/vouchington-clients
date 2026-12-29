using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ActiveBanReplacesJoinForThisMemberOnly(bool section)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    var current = new MutableStaffSessionStore();
    current.SetCurrent(new SessionSnapshot(new User("first", "first", Roles: [])));
    var detail = JsonNode.Parse(Fixture("web.communities.show.default"))!;
    detail["has_active_ban"] = true;
    var service = new ApiCommunitiesService(Client(
        detail.ToJsonString(), Fixture("web.communities.members.default"),
        Fixture("web.communities.posts.default"), Fixture("web.communities.list-items.counts.default"),
        Fixture("web.communities.show.default"), Fixture("web.communities.members.default"),
        Fixture("web.communities.posts.default"), Fixture("web.communities.list-items.counts.default")));
    using var model = new CommunityDetailViewModel(service, current);
    ContentPage page = section ? new CommunityOverviewPage(model, current) : new CommunityDetailPage(model, current);
    var type = section ? typeof(CommunitySectionPage) : typeof(CommunityDetailPage);
    var join = Assert.IsType<Button>(type.GetField("joinButton", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(page));
    var token = TestContext.Current.CancellationToken;
    await model.LoadAsync("test-community", token);
    var bans = PersonalBansButton(page);
    Assert.False(join.IsVisible);
    AssertOpensPersonalBans(bans);
    current.SetCurrent(new SessionSnapshot(new User("next", "next", Roles: [])));
    Assert.False(model.HasActiveBan);
    Assert.False(model.CanJoin);
    await model.LoadAsync("test-community", token);
    Assert.True(join.IsVisible);
    Assert.False(bans.IsVisible);
  }

  [Fact]
  public async Task DirectoryBanLinkFollowsOnlyTheMatchingRowAndResetsOnAccountChange()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    var session = new MutableStaffSessionStore();
    session.SetCurrent(new SessionSnapshot(new User("first", "first", Roles: [])));
    var data = JsonNode.Parse(Fixture("entity-provenance.communities"))!;
    data["active_ban_community_ids"] = new JsonArray("community-1-mcp");
    var model = new CommunityBrowseViewModel(new ApiCommunitiesService(Client(data.ToJsonString(), "not-json")));
    var page = new CommunityBrowsePage(model, session);
    var collection = Assert.Single(VisualTreeElements.Descendants<CollectionView>(page));
    var card = Assert.IsType<VerticalStackLayout>(collection.ItemTemplate.CreateContent());
    var loaded = WaitForResultsAsync(model, hasStaffFacts: false);
    InvokeLifecycle(page, "OnAppearing");
    try
    {
      await loaded;
      var rows = Assert.IsAssignableFrom<IReadOnlyList<CommunityBrowseRow>>(collection.ItemsSource);
      card.BindingContext = Assert.Single(rows, row => row.Id == "community-1-mcp");
      var bans = PersonalBansButton(card);
      AssertOpensPersonalBans(bans);
      card.BindingContext = Assert.Single(rows, row => row.Id == "community-1-api");
      Assert.False(bans.IsVisible);
      session.SetCurrent(new SessionSnapshot(new User("next", "next", Roles: [])));
      var refreshed = Assert.IsAssignableFrom<IReadOnlyList<CommunityBrowseRow>>(collection.ItemsSource);
      Assert.NotEmpty(refreshed);
      Assert.All(refreshed, row => Assert.False(row.HasActiveBan));
    }
    finally
    {
      InvokeLifecycle(page, "OnDisappearing");
    }
  }

  private static Button PersonalBansButton(Element element) =>
      Assert.Single(VisualTreeElements.Descendants<Button>(element), button => button.AutomationId == "community-personal-bans");

  private static void AssertOpensPersonalBans(Button button)
  {
    Assert.True(button.IsVisible);
    Uri? target = null;
    AppLinkDispatcher.Attach(uri => { target = uri; return Task.CompletedTask; });
    try
    {
      button.SendClicked();
      Assert.NotNull(target);
      var resolved = NativeDeepLinkResolver.Resolve(target, new NavigationViewer(true, []));
      Assert.True(MemberAppealsRoutes.TryResolve(resolved.Match?.Path, out var route));
      Assert.Equal(MemberAppealsRoute.Bans, route);
    }
    finally
    {
      AppLinkDispatcher.Attach(_ => Task.CompletedTask);
    }
  }
}
