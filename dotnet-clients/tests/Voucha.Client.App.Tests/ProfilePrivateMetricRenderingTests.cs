using System.Reflection;
using System.Text.Json;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.App.Support;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Images;
using Voucha.Client.Core.LandingPages;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Profiles;
using Voucha.Client.Core.Settings;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed partial class ProfilePrivateMetricRenderingTests
{
  [Theory]
  [InlineData("posts_saved", true, "1,000+")]
  [InlineData("posts_saved", false, "1,000")]
  [InlineData("posts_saved", null, "1,000")]
  [InlineData("rss_feed_items_hidden", true, "1,000+")]
  [InlineData("rss_feed_items_hidden", false, "1,000")]
  [InlineData("rss_feed_items_hidden", null, "1,000")]
  [InlineData("rss_feed_items_saved", true, "1,000+")]
  [InlineData("topics_subscribed_news", false, "1,000")]
  public async Task OwnRowsRenderCapFlagsAndDisappearOnPublicNavigation(string key, bool? capped, string count)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var styleKey in new[] { "Body", "Eyebrow", "Headline", "Metadata" })
      app.Resources[styleKey] = new Style(typeof(Label));
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(controller);
    app.Resources["UiLocalizedValue"] = new UiLocalizedValueConverter(localization);
    app.Resources["UiLocaleVersion"] = new UiLocaleVersion(controller);
    app.Resources["ProfilePlacementImageSource96"] = new PlacementImageSourceConverter(
        new AppConfig(new Uri("https://api.test"), ImageBaseUrl: new Uri("https://images.test")), 96);
    var settings = DispatchProxy.Create<ISettingsService, MetricSettingsProxy>();
    ((MetricSettingsProxy)(object)settings).Metrics = new UserMetrics("user_metrics", "user-1", new UserMetricsCount(),
        PrivateCount: new Dictionary<string, int> { [key] = 1000 },
        PrivateCountCapped: capped is bool value ? new Dictionary<string, bool> { [key] = value } : null);
    using var model = new ProfileViewModel(settings,
        DispatchProxy.Create<ILandingPagesService, ProfilePageLocalAvatarPreviewTests.UnusedService>(),
        DispatchProxy.Create<IPostsService, ProfilePageLocalAvatarPreviewTests.PostsProxy>(),
        DispatchProxy.Create<IImageUploadService, ProfilePageLocalAvatarPreviewTests.UnusedService>(),
        new AppConfig(new Uri("https://api.test")), localization, controller);
    var page = new ProfilePage(model);
    var rows = page.FindByName<VerticalStackLayout>("PrivateMetrics");
    Assert.False(rows.IsVisible);

    model.SetCurrentViewer("user-1", "alice");
    await model.LoadOwnAsync(TestContext.Current.CancellationToken);

    Assert.True(rows.IsVisible);
    var row = Assert.IsType<Grid>(Assert.Single(rows.Children));
    Assert.Equal(Assert.Single(model.PrivateMetricRows).Label, row.Children.OfType<Label>().First().Text);
    Assert.Equal(count, row.Children.OfType<Label>().Last().Text);
    controller.ApplySavedLocale("es");
    row = Assert.IsType<Grid>(Assert.Single(rows.Children));
    Assert.Equal(capped == true ? "1.000+" : "1.000", row.Children.OfType<Label>().Last().Text);

    await model.LoadPublicAsync("alice", cancellationToken: TestContext.Current.CancellationToken);

    Assert.False(rows.IsVisible);
    Assert.Empty(rows.Children);
  }

  [Theory]
  [InlineData(NativeUserProfileSection.Friends, NativeUserProfileCollectionKind.UsersFollowing)]
  [InlineData(NativeUserProfileSection.Sources, NativeUserProfileCollectionKind.SourcesAll)]
  public async Task DeniedListsStayHiddenOnTheSelectedRouteEvenWithCounts(
      NativeUserProfileSection section, NativeUserProfileCollectionKind selected)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var styleKey in new[] { "Body", "Eyebrow", "Headline", "Metadata" })
      app.Resources[styleKey] = new Style(typeof(Label));
    app.Resources["UiLocalizedValue"] = new UiLocalizedValueConverter(UiLocalization.English);
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    app.Resources["UiLocaleVersion"] = new UiLocaleVersion(controller);
    app.Resources["ProfilePlacementImageSource96"] = new PlacementImageSourceConverter(
        new AppConfig(new Uri("https://api.test"), ImageBaseUrl: new Uri("https://images.test")), 96);
    var settings = DispatchProxy.Create<ISettingsService, MetricSettingsProxy>();
    var proxy = (MetricSettingsProxy)(object)settings;
    var profile = JsonSerializer.Deserialize<UserResponse>(
        ApiFixtureLoader.LoadResponse("native.users.profile.restricted"), VouchaApiJson.Options)!;
    var counts = new UserMetricsCount(Reviews: 1, UsersFollowing: 2, UsersFollowers: 4, TopicsFollowing: 3,
        RssFeedsFollowing: 1, CommunitiesMember: 1);
    proxy.Metrics = profile.UserMetrics! with { Count = counts };
    using var model = new ProfileViewModel(settings,
        DispatchProxy.Create<ILandingPagesService, ProfilePageLocalAvatarPreviewTests.UnusedService>(),
        DispatchProxy.Create<IPostsService, ProfilePageLocalAvatarPreviewTests.PostsProxy>(),
        DispatchProxy.Create<IImageUploadService, ProfilePageLocalAvatarPreviewTests.UnusedService>(),
        new AppConfig(new Uri("https://api.test")), UiLocalization.English, controller);
    var page = new ProfilePage(model);
    await model.LoadPublicScopeAsync("alice", new(section, selected), TestContext.Current.CancellationToken);

    ProfileScopeTabRow[] VisibleTabs() => VisualTreeElements.Descendants<Button>(page)
        .Where(button => button.Parent is VerticalStackLayout { IsVisible: true })
        .Select(button => button.CommandParameter).OfType<ProfileScopeTabRow>().ToArray();
    Assert.Equal([NativeUserProfileSection.Overview, NativeUserProfileSection.Posts, NativeUserProfileSection.ReferralLinks],
        VisibleTabs().Select(row => row.Section));

    proxy.Metrics = proxy.Metrics with { ListsVisible = new Dictionary<string, bool> { ["users_followers"] = true } };
    await model.LoadPublicScopeAsync("alice",
        new(NativeUserProfileSection.Friends, NativeUserProfileCollectionKind.UsersFollowing), TestContext.Current.CancellationToken);
    Assert.True(model.IsOverviewScope);
    var visibleFriends = Assert.Single(VisibleTabs(), row => row.Section == NativeUserProfileSection.Friends);
    Assert.Equal(NativeUserProfileCollectionKind.UsersFollowers, visibleFriends.Collection);
    await model.SelectScopeAsync(visibleFriends.Collection, TestContext.Current.CancellationToken);
    var friends = VisibleTabs().Where(row => row.Section == NativeUserProfileSection.Friends).ToArray();
    Assert.Equal(2, friends.Length);
    Assert.All(friends, row =>
    {
      Assert.Equal(NativeUserProfileCollectionKind.UsersFollowers, row.Collection);
      Assert.Equal(4, row.Count);
    });
  }

  [Theory]
  [InlineData(null)]
  [InlineData("user-2")]
  public async Task SessionCallbackRemovesCachedPrivateRowsOnLogoutOrAccountSwitch(string? nextUserId)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var styleKey in new[] { "Body", "Eyebrow", "Headline", "Metadata" })
      app.Resources[styleKey] = new Style(typeof(Label));
    app.Resources["UiLocalizedValue"] = new UiLocalizedValueConverter(UiLocalization.English);
    app.Resources["UiLocaleVersion"] = new UiLocaleVersion(new UiLocaleController(new StubDeviceLanguageProvider("en")));
    app.Resources["ProfilePlacementImageSource96"] = new PlacementImageSourceConverter(
        new AppConfig(new Uri("https://api.test"), ImageBaseUrl: new Uri("https://images.test")), 96);
    var settings = DispatchProxy.Create<ISettingsService, MetricSettingsProxy>();
    ((MetricSettingsProxy)(object)settings).Metrics = new UserMetrics("user_metrics", "user-1", new UserMetricsCount(),
        PrivateCount: new Dictionary<string, int> { ["rss_feed_items_hidden"] = 1000 });
    using var model = new ProfileViewModel(settings,
        DispatchProxy.Create<ILandingPagesService, ProfilePageLocalAvatarPreviewTests.UnusedService>(),
        DispatchProxy.Create<IPostsService, ProfilePageLocalAvatarPreviewTests.PostsProxy>(),
        DispatchProxy.Create<IImageUploadService, ProfilePageLocalAvatarPreviewTests.UnusedService>(),
        new AppConfig(new Uri("https://api.test")));
    var session = new MetricSessionStore();
    var page = new ProfilePage(model);
    page.AttachMetricSession(session);
    await model.LoadOwnAsync(TestContext.Current.CancellationToken);
    var rows = page.FindByName<VerticalStackLayout>("PrivateMetrics");
    Assert.True(rows.IsVisible);
    Assert.Single(rows.Children);

    session.ChangeIdentity(nextUserId);
    await page.SessionRefreshTask;

    Assert.False(rows.IsVisible);
    Assert.Empty(rows.Children);
    Assert.Empty(model.PrivateMetricRows);
  }

  [Fact]
  public async Task OpenPublicProfileRefreshesTabsAfterSignInAccountSwitchAndSignOut()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var styleKey in new[] { "Body", "Eyebrow", "Headline", "Metadata" })
      app.Resources[styleKey] = new Style(typeof(Label));
    app.Resources["UiLocalizedValue"] = new UiLocalizedValueConverter(UiLocalization.English);
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    app.Resources["UiLocaleVersion"] = new UiLocaleVersion(controller);
    app.Resources["ProfilePlacementImageSource96"] = new PlacementImageSourceConverter(
        new AppConfig(new Uri("https://api.test"), ImageBaseUrl: new Uri("https://images.test")), 96);
    var settings = DispatchProxy.Create<ISettingsService, MetricSettingsProxy>();
    var proxy = (MetricSettingsProxy)(object)settings;
    var counts = new UserMetricsCount(Reviews: 1, UsersFollowing: 2, UsersFollowers: 4, TopicsFollowing: 3,
        RssFeedsFollowing: 1, CommunitiesMember: 1);
    proxy.Metrics = new UserMetrics("user_metrics", "user-1", counts, ListsVisible: new Dictionary<string, bool>());
    using var model = new ProfileViewModel(settings,
        DispatchProxy.Create<ILandingPagesService, ProfilePageLocalAvatarPreviewTests.UnusedService>(),
        DispatchProxy.Create<IPostsService, ProfilePageLocalAvatarPreviewTests.PostsProxy>(),
        DispatchProxy.Create<IImageUploadService, ProfilePageLocalAvatarPreviewTests.UnusedService>(),
        new AppConfig(new Uri("https://api.test")), UiLocalization.English, controller);
    var page = new ProfilePage(model);
    var session = new MetricSessionStore();
    var tags = new RecordingHandler(new[] { "Editor", "Member", "Author" }.Select(title => new RecordedResponse(
        $$$$"""
        {"results":[{"id":"relation"}],"page_info":{"has_next_page":false},
         "entity_relations":{"relation":{"id":"relation","object_id":"topic","object_data":{"label":"{{{{title}}}}"},
         "votes_score_net":3,"votes_count_up":3,"votes_count_down":0}},"election_votes":{}}
        """)).ToArray());
    using var http = new HttpClient(tags) { BaseAddress = new Uri("https://api.test") };
    model.ConfigureUserTagClient(new VouchaApiClient(http));
    session.ChangeIdentity(null);
    page.AttachMetricSession(session, "alice");
    await model.LoadPublicScopeAsync("alice", NativeUserProfileScope.Overview, TestContext.Current.CancellationToken);
    bool HasFriends() => VisualTreeElements.Descendants<Button>(page).Any(button =>
        button.Parent is VerticalStackLayout { IsVisible: true } &&
        button.CommandParameter is ProfileScopeTabRow { Section: NativeUserProfileSection.Friends });
    Assert.False(HasFriends());
    foreach (var (viewer, tag) in new[] { ("user-2", "Editor"), ("user-3", "Member"), ("user-2", "Author"), (null, null) })
    {
      var allowed = viewer == "user-2";
      proxy.Metrics = proxy.Metrics with { ListsVisible = new Dictionary<string, bool> { ["users_followers"] = allowed } };
      session.ChangeIdentity(viewer);
      await page.SessionRefreshTask;
      Assert.Equal(allowed, HasFriends());
      if (tag is null) Assert.Empty(model.UserTags);
      else Assert.Equal(tag, Assert.Single(model.UserTags).Title);
    }
    Assert.Equal(Enumerable.Repeat("alice", 5), proxy.Requests);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("member")]
  [InlineData("admin")]
  public async Task PublicProfileDropsAdminPagesWhenTheViewerLosesAccess(string? nextUser)
  {
    using var controller = PrepareAdminProfile();
    var service = DispatchProxy.Create<ILandingPagesService, ProfilePagesProxy>();
    using var model = new ProfileViewModel(DispatchProxy.Create<ISettingsService, MetricSettingsProxy>(), service,
        DispatchProxy.Create<IPostsService, ProfilePageLocalAvatarPreviewTests.PostsProxy>(),
        DispatchProxy.Create<IImageUploadService, ProfilePageLocalAvatarPreviewTests.UnusedService>(),
        new AppConfig(new Uri("https://api.test")), UiLocalization.English, controller);
    var page = new ProfilePage(model);
    var session = new MetricSessionStore();
    session.ChangeIdentity("admin", ["administrator"]);
    page.AttachMetricSession(session, "alice");
    await model.LoadPublicScopeAsync("alice", NativeUserProfileScope.Overview, TestContext.Current.CancellationToken);
    await model.LoadAdminLandingPagesAsync("user-1", true, TestContext.Current.CancellationToken);
    Assert.True(model.CanShowAdminLandingPages);
    Assert.Single(model.AdminLandingPages);

    session.ChangeIdentity(nextUser, ["moderator"]);
    await page.SessionRefreshTask;
    Assert.False(model.CanShowAdminLandingPages);
    Assert.Empty(model.AdminLandingPages);

    session.ChangeIdentity("admin", ["administrator"]);
    await page.SessionRefreshTask;
    Assert.True(model.CanShowAdminLandingPages);
    Assert.Single(model.AdminLandingPages);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task PublicProfileRefreshRestoresAdminPagesAfterFailedOrPendingViewerReload(bool interrupted)
  {
    using var controller = PrepareAdminProfile();
    var service = DispatchProxy.Create<ILandingPagesService, ProfilePagesProxy>();
    var settings = DispatchProxy.Create<ISettingsService, MetricSettingsProxy>();
    using var model = new ProfileViewModel(settings, service,
        DispatchProxy.Create<IPostsService, ProfilePageLocalAvatarPreviewTests.PostsProxy>(),
        DispatchProxy.Create<IImageUploadService, ProfilePageLocalAvatarPreviewTests.UnusedService>(),
        new AppConfig(new Uri("https://api.test")), UiLocalization.English, controller);
    var page = new ProfilePage(model);
    var session = new MetricSessionStore();
    page.AttachMetricSession(session, "alice");
    await model.LoadPublicScopeAsync("alice", NativeUserProfileScope.Overview, TestContext.Current.CancellationToken);
    var pending = new TaskCompletionSource<UserResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    ((MetricSettingsProxy)(object)settings).NextProfile = pending.Task;
    session.ChangeIdentity("admin", ["administrator"]);
    Assert.False(page.SessionRefreshTask.IsCompleted);
    if (!interrupted)
    {
      pending.SetException(new HttpRequestException());
      await page.SessionRefreshTask;
    }
    Assert.False(model.CanShowAdminLandingPages);
    var refresh = Assert.Single(VisualTreeElements.Descendants<Button>(page), button => button.AutomationId == "refresh-profile");
    refresh.SendClicked();
    Assert.True(model.CanShowAdminLandingPages);
    Assert.Single(model.AdminLandingPages);
    if (interrupted)
    {
      pending.SetException(new HttpRequestException());
      await page.SessionRefreshTask;
      Assert.True(model.CanShowAdminLandingPages);
      Assert.Single(model.AdminLandingPages);
    }
  }

  private static UiLocaleController PrepareAdminProfile()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var key in new[] { "Body", "Eyebrow", "Headline", "Metadata" }) app.Resources[key] = new Style(typeof(Label));
    app.Resources["UiLocalizedValue"] = new UiLocalizedValueConverter(UiLocalization.English);
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    app.Resources["UiLocaleVersion"] = new UiLocaleVersion(controller);
    app.Resources["ProfilePlacementImageSource96"] = new PlacementImageSourceConverter(
        new AppConfig(new Uri("https://api.test"), ImageBaseUrl: new Uri("https://images.test")), 96);
    return controller;
  }

  public class ProfilePagesProxy : DispatchProxy
  {
    private static LandingPagesResponse Response => new([
        new LandingPage("page", "user-1", "Title", "Subtitle", "title", true, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch)
    ], new PageInfo(null, false, null));

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod?.Name == nameof(ILandingPagesService.FetchAdminUserLandingPagesAsync)
            ? Task.FromResult(Response)
            : throw new InvalidOperationException();
  }

  private sealed class MetricSessionStore : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public SessionSnapshot Current { get; private set; } = new(new User("user-1", "alice"));
    public void ChangeIdentity(string? userId, string[]? roles = null)
    {
      Current = new SessionSnapshot(userId is null ? null : new User(userId, "next", Roles: roles));
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
    }
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }

  public class MetricSettingsProxy : DispatchProxy
  {
    public UserMetrics? Metrics { get; set; }
    public Task<UserResponse>? NextProfile { get; set; }
    public List<string> Requests { get; } = [];

    private Task<UserResponse> ReadProfile(string profile)
    {
      if (NextProfile is { } pending)
      {
        NextProfile = null;
        return pending;
      }
      Requests.Add(profile);
      return Task.FromResult(new UserResponse(new User("user-1", "alice"), Metrics));
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
    {
      nameof(ISettingsService.FetchMyIdentityAsync) => Task.FromResult(new MyIdentityResponse(new User("user-1", "alice"))),
      nameof(ISettingsService.FetchUserAsync) => ReadProfile((string)args![0]!),
      _ => throw new InvalidOperationException($"Unexpected settings call: {targetMethod?.Name}"),
    };
  }
}
