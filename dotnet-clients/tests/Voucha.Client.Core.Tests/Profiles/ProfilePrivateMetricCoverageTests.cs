using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Profiles;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Profiles;

public sealed partial class ProfileViewModelSafetyTests
{
  private static readonly Dictionary<string, string> NewMetricLabels = new()
  {
    ["rss_feed_items_saved"] = "Saved RSS Items",
    ["rss_feed_items_viewed"] = "Recently Viewed RSS Items",
    ["rss_feeds_subscribed"] = "Subscribed RSS Feeds",
    ["rss_feeds_muted"] = "Muted RSS Feeds",
    ["rss_feeds_viewed"] = "Recently Viewed RSS Feeds",
    ["topics_subscribed_posts"] = "Topics Subscribed for Posts",
    ["topics_subscribed_news"] = "Topics Subscribed for News",
    ["rss_feed_items_hidden"] = "Hidden RSS Items",
  };

  [Fact]
  public async Task PreviousViewersLateProfileCannotRestoreDeniedTabs()
  {
    var user = new User("profile", "alice");
    var metrics = new UserMetrics("user_metrics", user.Id, new UserMetricsCount(UsersFollowers: 2),
        ListsVisible: new Dictionary<string, bool> { ["users_followers"] = true });
    var allowed = new UserResponse(user, metrics);
    var denied = new UserResponse(user, metrics with { ListsVisible = new Dictionary<string, bool>() });
    var late = new TaskCompletionSource<UserResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var reads = new Queue<Task<UserResponse>>([Task.FromResult(allowed), late.Task, Task.FromResult(denied)]);
    using var model = new ProfileViewModel(
        new RecordingSettingsService(user, fetch: reads.Dequeue),
        new RecordingLandingPagesService(), new RecordingPostsService(), new RecordingImageUploadService(),
        new AppConfig(new Uri("https://api.example.test")));
    bool HasFriends() => model.PrimaryTabs.Single(row => row.Section == NativeUserProfileSection.Friends).IsVisible;
    Task Load() => model.LoadPublicScopeAsync("alice", NativeUserProfileScope.Overview, TestContext.Current.CancellationToken);

    model.SetCurrentViewer("first", "first");
    await Load();
    Assert.True(HasFriends());
    model.SetCurrentViewer("second", "second");
    var pending = Load();
    Assert.False(HasFriends());
    model.SetCurrentViewer(null, null);
    await Load();
    late.SetResult(allowed);
    await pending;
    Assert.False(HasFriends());
  }

  [Fact]
  public async Task ViewerRefreshKeepsTheTabSelectedDuringTheRequest()
  {
    var user = new User("profile", "alice");
    var profile = new UserResponse(user, new UserMetrics("user_metrics", user.Id, new UserMetricsCount(Reviews: 1)));
    var next = new TaskCompletionSource<UserResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var reads = new Queue<Task<UserResponse>>([Task.FromResult(profile), next.Task]);
    using var model = new ProfileViewModel(
        new RecordingSettingsService(user, fetch: reads.Dequeue),
        new RecordingLandingPagesService(), new RecordingPostsService(), new RecordingImageUploadService(),
        new AppConfig(new Uri("https://api.example.test")));
    var token = TestContext.Current.CancellationToken;
    await model.LoadPublicScopeAsync("alice", NativeUserProfileScope.Overview, token);
    model.SetCurrentViewer("second", "second");
    var loading = model.LoadPublicScopeAsync("alice", model.ProfileScope, token);
    await model.SelectScopeAsync(NativeUserProfileCollectionKind.PostsAll, token);
    Assert.Equal(NativeUserProfileSection.Posts, model.ProfileScope.Section);
    next.SetResult(profile);
    await loading;
    Assert.Equal(NativeUserProfileSection.Posts, model.ProfileScope.Section);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task SwitchingViewersDropsLoadedFriendsAndDoesNotReopenDeniedCollection(bool fail)
  {
    var user = new User("profile", "alice");
    var allowed = new UserMetrics("user_metrics", user.Id, new UserMetricsCount(UsersFollowing: 2),
        ListsVisible: new Dictionary<string, bool> { ["users_following"] = true });
    var next = new TaskCompletionSource<UserResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var reads = new Queue<Task<UserResponse>>([Task.FromResult(new UserResponse(user, allowed)), next.Task]);
    using var model = new ProfileViewModel(
        new RecordingSettingsService(user, fetch: reads.Dequeue),
        new RecordingLandingPagesService(), new RecordingPostsService(), new RecordingImageUploadService(),
        new AppConfig(new Uri("https://api.example.test")));
    var collections = new RecordingProfileCollectionsService { HasNextPage = true };
    model.ConfigureProfileCollectionsService(collections);
    model.SetCurrentViewer("first", "first");
    var friends = new NativeUserProfileScope(NativeUserProfileSection.Friends, NativeUserProfileCollectionKind.UsersFollowing);
    await model.LoadPublicScopeAsync("alice", friends, TestContext.Current.CancellationToken);
    Assert.Single(model.FriendItems);
    Assert.True(model.CanLoadMore);

    model.SetCurrentViewer("second", "second");
    var loading = model.LoadPublicScopeAsync("alice", model.ProfileScope, TestContext.Current.CancellationToken);
    Assert.Empty(model.FriendItems);
    Assert.False(model.CanLoadMore);
    if (fail) next.SetException(new HttpRequestException("offline"));
    else next.SetResult(new UserResponse(user, allowed with { ListsVisible = new Dictionary<string, bool>() }));
    await loading;
    Assert.Empty(model.FriendItems);
    Assert.Single(collections.Calls);
    if (!fail) Assert.True(model.IsOverviewScope);
  }

  [Fact]
  public async Task DeniedProfileTabsCannotDispatchEvenWhenAStaleButtonIsSelected()
  {
    var profile = LoadProfile("native.users.profile.restricted");
    var service = new RecordingProfileCollectionsService();
    using var model = NewViewModel(profile.User, metrics: profile.UserMetrics);
    model.ConfigureProfileCollectionsService(service);
    await model.LoadPublicScopeAsync("restricted", NativeUserProfileScope.Overview, TestContext.Current.CancellationToken);
    foreach (var kind in new[]
    {
      NativeUserProfileCollectionKind.TopicsFollowing, NativeUserProfileCollectionKind.UsersFollowing,
      NativeUserProfileCollectionKind.UsersFollowers, NativeUserProfileCollectionKind.CommunitiesMember,
      NativeUserProfileCollectionKind.SourcesAll, NativeUserProfileCollectionKind.SourcesNews,
      NativeUserProfileCollectionKind.SourcesPodcasts, NativeUserProfileCollectionKind.SourcesVideos,
    })
    {
      await model.SelectScopeAsync(kind, TestContext.Current.CancellationToken);
    }
    Assert.Empty(service.Calls);
    Assert.True(model.IsOverviewScope);
  }

  [Fact]
  public async Task OwnerFixtureRendersEveryPrivateMetricAndCappedOnesWithPlus()
  {
    var profile = LoadProfile("native.users.profile.private-counts.owner");
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var model = NewViewModel(profile.User, metrics: profile.UserMetrics,
        localization: new UiLocalization(controller), localeController: controller);
    model.SetCurrentViewer(profile.User.Id, profile.User.Username);
    await model.LoadOwnAsync(TestContext.Current.CancellationToken);

    var rows = model.PrivateMetricRows.ToDictionary(row => row.Key);
    Assert.Equal(26, rows.Count);
    Assert.Equal(profile.UserMetrics!.PrivateCount!.Keys.Order(), rows.Keys.Order());
    var capped = new HashSet<string> { "rss_feed_items_hidden", "rss_feed_items_saved", "topics_viewed" };
    foreach (var (key, row) in rows)
    {
      Assert.Equal(capped.Contains(key), row.IsCapped);
      Assert.Equal(capped.Contains(key) ? "1,000+" : profile.UserMetrics.PrivateCount[key].ToString(), row.CountLabel);
    }
    foreach (var (key, label) in NewMetricLabels) Assert.Equal(label, rows[key].Label);
    Assert.Equal(26, rows.Values.Select(row => row.Label).Distinct().Count());
    controller.ApplySavedLocale("es");
    Assert.Equal("1.000+", model.PrivateMetricRows.Single(row => row.Key == "rss_feed_items_saved").CountLabel);
  }

  [Theory]
  [InlineData("native.users.profile.default")]
  [InlineData("native.users.profile.restricted")]
  public async Task NonOwnerFixturesShowNoPrivateRows(string fixture)
  {
    var profile = LoadProfile(fixture);
    Assert.Null(profile.UserMetrics?.PrivateCount);
    using var model = NewViewModel(profile.User, metrics: profile.UserMetrics);
    model.SetCurrentViewer(profile.User.Id, profile.User.Username);
    await model.LoadOwnAsync(TestContext.Current.CancellationToken);
    Assert.Empty(model.PrivateMetricRows);
    Assert.False(model.HasPrivateMetrics);
  }

  [Fact]
  public async Task MissingNewMetricsProduceNoRowsAndNoInventedZeros()
  {
    var profile = LoadProfile("native.users.profile.private-counts.owner");
    var counts = profile.UserMetrics!.PrivateCount!
        .Where(entry => !NewMetricLabels.ContainsKey(entry.Key)).ToDictionary(e => e.Key, e => e.Value);
    var metrics = profile.UserMetrics with { PrivateCount = counts, PrivateCountCapped = null };
    using var model = NewViewModel(profile.User, metrics: metrics);
    model.SetCurrentViewer(profile.User.Id, profile.User.Username);
    await model.LoadOwnAsync(TestContext.Current.CancellationToken);

    Assert.Equal(counts.Count, model.PrivateMetricRows.Count);
    Assert.DoesNotContain(model.PrivateMetricRows, row => NewMetricLabels.ContainsKey(row.Key));
  }

  private static UserResponse LoadProfile(string fixture) =>
      JsonSerializer.Deserialize<UserResponse>(ApiFixtureLoader.LoadResponse(fixture), VouchaApiJson.Options)!;
}
