using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class CommunityPlacementRenderingTests
{
  [Fact]
  public void BrowsePickerStartsWithDiscoveryAndChangesTheRequestedOrder()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var signals = new PublicEntityProvenanceRenderingTests.CapturedFilters();
    var model = new CommunityBrowseViewModel(new ApiCommunitiesService(Client(Fixture("web.communities.search.default"))),
        new UiLocalization(controller), controller, signals);
    var page = new CommunityBrowsePage(model, new AnonymousSessionStore(), Config());
    var picker = Assert.Single(VisualTreeElements.Descendants<Picker>(page));

    Assert.Equal("Discovery", picker.SelectedItem);
    Assert.Equal(new[] { "Discovery", "Most Members", "Name A-Z" }, picker.Items);
    Assert.Empty(signals.Filters);
    picker.SelectedIndex = 1;
    picker.SelectedIndex = 1;
    Assert.Single(signals.Filters);
    Assert.Equal(CommunityBrowseSort.Members, model.Sort);

    controller.ApplySavedLocale("es");
    Assert.Equal(new[] { "Descubrimiento", "Más miembros", "Nombre A-Z" }, picker.Items);
    Assert.Equal("Más miembros", picker.SelectedItem);
    Assert.Single(signals.Filters);
    Assert.Equal(CommunityBrowseSort.Members, model.Sort);
  }

  [Theory]
  [InlineData("https://images.test")]
  [InlineData("https://replacement-images.test")]
  public async Task OverviewRendersOnlyRevisionBoundCommunityPlacements(string imageHost)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var detail = Fixture("web.communities.show.default");
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(Client(
        detail, Fixture("web.communities.members.default"), Fixture("web.communities.posts.default"),
        Fixture("web.communities.list-items.counts.default"))));
    var page = new CommunityOverviewPage(model, new AnonymousSessionStore(), Config(imageHost));

    await model.LoadAsync("test-community", TestContext.Current.CancellationToken);

    var images = VisualTreeElements.Descendants<Image>(page).ToDictionary(image => image.AutomationId);
    Assert.Equal(new Uri($"{imageHost}/images/placements/00000000-0000-7000-8000-000000000305/5/00000000-0000-7000-8000-000000000204?w=960"),
        Assert.IsType<UriImageSource>(images["community-banner-image"].Source).Uri);
    Assert.Equal(new Uri($"{imageHost}/images/placements/00000000-0000-7000-8000-000000000304/2/00000000-0000-7000-8000-000000000203?w=96"),
        Assert.IsType<UriImageSource>(images["community-profile-image"].Source).Uri);
    Assert.True(images["community-banner-image"].IsVisible);
    Assert.True(images["community-profile-image"].IsVisible);
    Assert.False(AutomationProperties.GetIsInAccessibleTree(images["community-profile-image"]));
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "Test Community");
  }

  [Fact]
  public async Task MissingCommunityPlacementsKeepTheNameAndHideRemoteImages()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var detail = JsonNode.Parse(Fixture("web.communities.show.default"))!;
    detail["community"]!["profile_image_placement"] = null;
    detail["community"]!["banner_image_placement"] = null;
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(Client(
        detail.ToJsonString(), Fixture("web.communities.members.default"), Fixture("web.communities.posts.default"),
        Fixture("web.communities.list-items.counts.default"))));
    var page = new CommunityOverviewPage(model, new AnonymousSessionStore(), Config());

    await model.LoadAsync("test-community", TestContext.Current.CancellationToken);

    var images = VisualTreeElements.Descendants<Image>(page).ToDictionary(image => image.AutomationId);
    Assert.Null(images["community-banner-image"].Source);
    Assert.Null(images["community-profile-image"].Source);
    Assert.False(images["community-banner-image"].IsVisible);
    Assert.False(images["community-profile-image"].IsVisible);
    Assert.False(AutomationProperties.GetIsInAccessibleTree(images["community-profile-image"]));
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "Test Community");
  }

  [Theory]
  [InlineData("https://images.test")]
  [InlineData("https://replacement-images.test")]
  public void BrowseCardsUsePlacementIdentityAndHideMissingAvatars(string imageHost)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var page = new CommunityBrowsePage(
        new CommunityBrowseViewModel(new ApiCommunitiesService(Client("{}"))),
        new AnonymousSessionStore(), Config(imageHost));
    var collection = Assert.Single(VisualTreeElements.Descendants<CollectionView>(page));
    var card = Assert.IsType<VerticalStackLayout>(collection.ItemTemplate.CreateContent());
    var avatar = Assert.Single(VisualTreeElements.Descendants<Image>(card), image => image.AutomationId == "community-profile-image");
    var row = new CommunityBrowseRow("community-1", "Community", "community", 0, 0, false,
        ProfileImagePlacement: new TopicImagePlacement("avatar-1", "profile-placement", 7));

    card.BindingContext = row;

    Assert.Equal(new Uri($"{imageHost}/images/placements/profile-placement/7/avatar-1?w=96"),
        Assert.IsType<UriImageSource>(avatar.Source).Uri);
    Assert.False(AutomationProperties.GetIsInAccessibleTree(avatar));
    Assert.Contains(VisualTreeElements.Descendants<Label>(card), label => label.Text == "Community");
    card.BindingContext = row with { ProfileImagePlacement = null };
    Assert.Null(avatar.Source);
    Assert.False(avatar.IsVisible);
  }

  [Theory]
  [InlineData("https://images.test")]
  [InlineData("https://replacement-images.test")]
  public async Task MemberRowsRenderOnlyThePublicUsersCanonicalPlacement(string imageHost)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var responses = new Dictionary<string, string>
    {
      ["/api/v1/communities/test-community"] = Fixture("web.communities.show.default"),
      ["/api/v1/communities/test-community/members"] = MutateMember(user => user["name"] = "Test User"),
      ["/api/v1/communities/test-community/posts"] = Fixture("web.communities.posts.default"),
      ["/api/v1/communities/test-community/list-items/counts"] = Fixture("web.communities.list-items.counts.default"),
    };
    var apiClient = new VouchaApiClient(new HttpClient(new RouteResponseHandler(responses))
    {
      BaseAddress = new Uri("https://api.test"),
    });
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(apiClient));
    var page = new CommunityMembersPage(model, new AnonymousSessionStore(), Config(imageHost));

    await model.LoadSurfaceAsync("test-community", CommunityDetailSurfaceSection.Members,
        TestContext.Current.CancellationToken);

    var collection = Assert.IsType<CollectionView>(typeof(CommunitySectionPage)
        .GetField("rowsView", BindingFlags.Instance | BindingFlags.NonPublic)!
        .GetValue(page));
    var member = Assert.IsType<CommunitySummaryRow>(Assert.Single((IEnumerable<object>)collection.ItemsSource!));
    var row = Assert.IsType<Grid>(collection.ItemTemplate!.CreateContent());
    row.BindingContext = member;
    var avatar = Assert.Single(VisualTreeElements.Descendants<Border>(row), border => border.AutomationId == "community-member-avatar");
    var avatarImage = Assert.Single(VisualTreeElements.Descendants<Image>(avatar), image => image.AutomationId == "community-member-avatar-image");

    Assert.Equal("Test User", member.Title);
    Assert.Equal("Owner", member.Subtitle);
    Assert.Equal(new Uri($"{imageHost}/images/placements/00000000-0000-7000-8000-000000000301/2/00000000-0000-7000-8000-000000000201?w=96"),
        Assert.IsType<UriImageSource>(avatarImage.Source).Uri);
    Assert.True(avatar.IsVisible);
    Assert.IsType<Microsoft.Maui.Controls.Shapes.Ellipse>(avatar.StrokeShape);
    Assert.False(AutomationProperties.GetIsInAccessibleTree(avatar));
    Assert.False(AutomationProperties.GetIsInAccessibleTree(avatarImage));
    Assert.Equal(new GridLength(40), row.ColumnDefinitions[0].Width);
    Assert.Equal(GridLength.Star, row.ColumnDefinitions[1].Width);
    Assert.Equal(8d, row.ColumnSpacing);
    var title = Assert.Single(VisualTreeElements.Descendants<Label>(row), label => label.Text == "Test User");
    Assert.Equal(LineBreakMode.WordWrap, title.LineBreakMode);

    row.BindingContext = member with
    {
      ProfileImagePlacement = new TopicImagePlacement("avatar-1", "", 2),
    };
    Assert.Null(avatarImage.Source);
    Assert.False(avatar.IsVisible);
    Assert.Equal(new GridLength(0), row.ColumnDefinitions[0].Width);
    Assert.Equal(0d, row.ColumnSpacing);
    row.BindingContext = member with { ProfileImagePlacement = null };
    Assert.Null(avatarImage.Source);
    Assert.False(avatar.IsVisible);
    Assert.Equal(new GridLength(0), row.ColumnDefinitions[0].Width);
    Assert.Equal(0d, row.ColumnSpacing);
  }

  [Fact]
  public async Task MemberRosterHidesPlacementForMissingWithheldDeletedAndAnonymousUsers()
  {
    const string legacyImageId = "00000000-0000-7000-8000-000000000201";
    await AssertMemberFallback(MutateMember(user =>
    {
      user["name"] = "Test User";
      user["profile_image_id"] = null;
      user.Remove("profile_image_placement");
    }), "Test User");

    var withheld = MutateMember(user =>
    {
      user.Remove("name");
      user.Remove("profile_image_placement");
    });
    Assert.Equal(legacyImageId, JsonNode.Parse(withheld)!["users"]!["user-1"]!["profile_image_id"]!.GetValue<string>());
    await AssertMemberFallback(withheld, "testuser");

    await AssertMemberFallback(MutateMember(_ => { }, removeUser: true), "Unknown user");

    var anonymous = MutateMember(user =>
    {
      user.Remove("name");
      user.Remove("username");
      user.Remove("profile_image_placement");
    });
    Assert.Equal(legacyImageId, JsonNode.Parse(anonymous)!["users"]!["user-1"]!["profile_image_id"]!.GetValue<string>());
    await AssertMemberFallback(anonymous, "Unknown user");
  }

  [Fact]
  public void NonMemberRowsDoNotConstructMemberAvatarControls()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(Client("{}")));
    var page = new CommunityPostsPage(model, new AnonymousSessionStore(), Config());
    var collection = Assert.IsType<CollectionView>(typeof(CommunitySectionPage)
        .GetField("rowsView", BindingFlags.Instance | BindingFlags.NonPublic)!
        .GetValue(page));

    var row = Assert.IsType<VerticalStackLayout>(collection.ItemTemplate!.CreateContent());

    Assert.DoesNotContain(VisualTreeElements.Descendants<Image>(row), image => image.AutomationId == "community-member-avatar-image");
    Assert.DoesNotContain(VisualTreeElements.Descendants<Border>(row), border => border.AutomationId == "community-member-avatar");
  }

  private static async Task AssertMemberFallback(string membersJson, string title)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var responses = new Dictionary<string, string>
    {
      ["/api/v1/communities/test-community"] = Fixture("web.communities.show.default"),
      ["/api/v1/communities/test-community/members"] = membersJson,
      ["/api/v1/communities/test-community/posts"] = Fixture("web.communities.posts.default"),
      ["/api/v1/communities/test-community/list-items/counts"] = Fixture("web.communities.list-items.counts.default"),
    };
    var apiClient = new VouchaApiClient(new HttpClient(new RouteResponseHandler(responses))
    {
      BaseAddress = new Uri("https://api.test"),
    });
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(apiClient));
    var page = new CommunityMembersPage(model, new AnonymousSessionStore(), Config());
    await model.LoadSurfaceAsync("test-community", CommunityDetailSurfaceSection.Members,
        TestContext.Current.CancellationToken);

    var collection = Assert.IsType<CollectionView>(typeof(CommunitySectionPage)
        .GetField("rowsView", BindingFlags.Instance | BindingFlags.NonPublic)!
        .GetValue(page));
    var member = Assert.IsType<CommunitySummaryRow>(Assert.Single((IEnumerable<object>)collection.ItemsSource!));
    var row = Assert.IsType<Grid>(collection.ItemTemplate!.CreateContent());
    row.BindingContext = member;
    var avatar = Assert.Single(VisualTreeElements.Descendants<Border>(row), border => border.AutomationId == "community-member-avatar");
    var avatarImage = Assert.Single(VisualTreeElements.Descendants<Image>(avatar), image => image.AutomationId == "community-member-avatar-image");

    Assert.Equal(title, member.Title);
    Assert.Equal("Owner", member.Subtitle);
    Assert.Null(avatarImage.Source);
    Assert.False(avatar.IsVisible);
    Assert.False(AutomationProperties.GetIsInAccessibleTree(avatar));
    Assert.False(AutomationProperties.GetIsInAccessibleTree(avatarImage));
    Assert.Equal(new GridLength(0), row.ColumnDefinitions[0].Width);
    var name = Assert.Single(VisualTreeElements.Descendants<Label>(row), label => label.Text == title);
    Assert.Equal(title, name.Text);
    Assert.Contains(VisualTreeElements.Descendants<Label>(row), label => label.Text == "Owner");
  }

  private static string MutateMember(Action<JsonObject> mutate, bool removeUser = false)
  {
    var root = JsonNode.Parse(Fixture("web.communities.members.default"))!.AsObject();
    var users = root["users"]!.AsObject();
    if (removeUser)
    {
      users.Remove("user-1");
    }
    else
    {
      mutate(users["user-1"]!.AsObject());
    }

    return root.ToJsonString();
  }

  private static AppConfig Config(string imageHost = "https://images.test") =>
      new(new Uri("https://api.test"), ImageBaseUrl: new Uri(imageHost));

  private static string Fixture(string id)
  {
    var manifest = JsonNode.Parse(File.ReadAllText(ContractPaths.ApiFixture("manifest.json")))!;
    var path = manifest["fixtures"]!.AsArray().Single(entry => (string?)entry?["id"] == id)!["bodyFile"]!.GetValue<string>();
    return File.ReadAllText(ContractPaths.ApiFixture(path));
  }

  private static VouchaApiClient Client(params string[] bodies) =>
      new(new HttpClient(new ResponseHandler(bodies)) { BaseAddress = new Uri("https://api.test") });

  private sealed class ResponseHandler(IEnumerable<string> bodies) : HttpMessageHandler
  {
    private readonly Queue<string> responses = new(bodies);
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
          Content = new StringContent(responses.Dequeue(), Encoding.UTF8, "application/json"),
          RequestMessage = request,
        });
  }

  private sealed class RouteResponseHandler(IReadOnlyDictionary<string, string> responses) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var path = request.RequestUri?.AbsolutePath ?? "";
      if (!responses.TryGetValue(path, out var body))
      {
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
        {
          RequestMessage = request,
        });
      }
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
        RequestMessage = request,
      });
    }
  }

}
