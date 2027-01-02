using System.Reflection;
using CommunityToolkit.Maui.Views;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Voucha.Client.Core.Content;
using Microsoft.Maui;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.NewsFeeds;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class RssFeedItemHackerNewsRenderedTests
{
  [Fact]
  public async Task OpenedArticleKeepsAnInPlaceReadActionAfterMarkingUnread()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var session = new SessionStore(new SessionSnapshot(new User("member", "ada")));
    var events = new EventsHandler();
    using var http = new HttpClient(events) { BaseAddress = new Uri("https://api.test") };
    using var services = new ServiceCollection()
        .AddSingleton<ISessionStore>(session)
        .AddSingleton<IProductSurfaceAnalytics>(new SessionProductSurfaceAnalytics(new VouchaApiClient(http), session))
        .BuildServiceProvider();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    const string id = "00000000-0000-7000-8000-000000000001";
    var service = new DetailService(new(id, "Story", "Source", "Body", null, DateTimeOffset.UnixEpoch));
    var page = new RssFeedItemDetailPage(service, services, id, NewsFeedItemKind.Article, new UiLocalization(locale), locale);
    var model = Assert.IsType<RssFeedItemDetailViewModel>(page.BindingContext);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Button ReadButton() => Assert.Single(page.GetVisualTreeDescendants().OfType<Button>(), b => b.AutomationId == "rss-item-read");
    var action = ReadButton();
    Assert.True(action.IsVisible);
    Assert.True(action.IsEnabled);
    Assert.Equal("Mark unread", action.Text);
    action.SendClicked();
    Assert.Same(action, ReadButton());
    Assert.True(action.IsVisible);
    Assert.Equal("Mark read", action.Text);
    Assert.Equal([(id, true), (id, false)], service.Writes);
    Assert.Equal("Story", model.UserContentTitle);
    var navigation = new NavigationPage(new ContentPage());
    await navigation.PushAsync(page);
    await events.Open.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    Lifecycle(page, "OnDisappearing");
    var analytics = services.GetRequiredService<IProductSurfaceAnalytics>();
    await events.WaitForFeedViewAsync(analytics);
    Assert.Equal(0, events.CloseCount);
    Lifecycle(page, "OnAppearing");
    var close = Assert.Single(page.GetVisualTreeDescendants().OfType<Button>(), b => b.AutomationId == "rss-item-close");
    close.SendClicked();
    var activity = await events.Close.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    await events.WaitForFeedViewAsync(analytics);
    Assert.Equal(1, events.CloseCount);
    Assert.Single(navigation.Navigation.NavigationStack);
    Assert.Equal(4, activity.EnumerateObject().Count());
    Assert.Equal("button", activity.GetProperty("method").GetString());
    Assert.Equal("rss_feed_item", activity.GetProperty("target_kind").GetString());
    Assert.Equal(id, activity.GetProperty("target_id").GetString());
  }

  [Theory]
  [InlineData(NewsFeedItemKind.Article)]
  [InlineData(NewsFeedItemKind.Media)]
  public async Task ArticleAndEpisodeDetailsRenderStoredReferencesAndRefreshAfterReload(NewsFeedItemKind kind)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var session = new SessionStore(SessionSnapshot.Anonymous);
    using var services = new ServiceCollection()
        .AddSingleton<ISessionStore>(session)
        .AddSingleton<IProductSurfaceAnalytics>(new SessionProductSurfaceAnalytics(new VouchaApiClient(new HttpClient()), session))
        .BuildServiceProvider();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var references = new HackerNewsReferences(1, 1,
        [new(303, 301, DateTimeOffset.UnixEpoch)], [new(301, 42, DateTimeOffset.UnixEpoch, 7)]);
    var service = new DetailService(new("item", "Title", "Source", "Summary", null, DateTimeOffset.UnixEpoch,
        kind, DurationSeconds: 1830, HackerNewsReferences: references));
    var localization = new UiLocalization(locale);
    var page = new RssFeedItemDetailPage(service, services, "item", kind, localization, locale);
    var model = Assert.IsType<RssFeedItemDetailViewModel>(page.BindingContext);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var duration = Assert.Single(page.GetVisualTreeDescendants().OfType<Label>(), label => label.Text == "30:30");
    Assert.True(duration.IsVisible);
    var control = Assert.Single(page.GetVisualTreeDescendants().OfType<HackerNewsReferencesView>());
    Assert.True(control.ShowDetails);
    Assert.True(control.IsVisible);
    Assert.Equal(2, control.Children.OfType<Button>().Count());
    var english = Assert.IsType<Label>(control.Children[0]).Text;
    locale.ApplySavedLocale("es");
    Assert.NotEqual(english, Assert.IsType<Label>(control.Children[0]).Text);
    service.Item = service.Item with { HackerNewsReferences = null, DurationSeconds = null };
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.False(duration.IsVisible);
    Assert.False(control.IsVisible);
    Assert.Empty(control.Children);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task VideoDetailPlayerReportsActualPlaybackAndSourceClickSeparately(bool direct)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    const string item = "00000000-0000-7000-8000-000000000001";
    var session = new SessionStore(new SessionSnapshot(new User("member", "ada")));
    var handler = new EventsHandler();
    var launcher = new SourceLauncher();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var services = new ServiceCollection()
        .AddSingleton<ISessionStore>(session)
        .AddSingleton<ILauncher>(launcher)
        .AddSingleton<IProductSurfaceAnalytics>(new SessionProductSurfaceAnalytics(new VouchaApiClient(http), session))
        .BuildServiceProvider();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var embed = UrlEmbedPreviews.From(new UrlEmbed(
        SourceUrl: "https://publisher.example/video", PlayerUrl: direct ? null : "https://player.vimeo.com/video/123",
        Mp4Url: "https://cdn.twit.tv/test-episode.mp4"));
    var service = new DetailService(new(item, "Title", "Source", "Summary", null, DateTimeOffset.UnixEpoch,
        NewsFeedItemKind.Media, ProtocolMediaType: "video", EmbedPreview: embed));
    var page = new RssFeedItemDetailPage(service, services, item, NewsFeedItemKind.Media, new UiLocalization(locale), locale);
    var navigation = new NavigationPage(page);
    var model = Assert.IsType<RssFeedItemDetailViewModel>(page.BindingContext);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var opened = await handler.Open.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    Assert.Equal(3, opened.EnumerateObject().Count());
    Assert.Equal("rss_feed_item", opened.GetProperty("target_kind").GetString());
    Assert.Equal(item, opened.GetProperty("target_id").GetString());
    var play = Assert.Single(page.GetVisualTreeDescendants().OfType<Button>(), button => button.AutomationId == "rss-embed-play");
    play.SendClicked();
    var player = Assert.IsType<EmbedPlayerPage>(navigation.Navigation.NavigationStack.Last());
    Assert.False(handler.Play.Task.IsCompleted);
    Lifecycle(player, "OnAppearing");
    var videos = player.GetVisualTreeDescendants().OfType<MediaElement>();
    if (direct)
    {
      var detached = Assert.Single(videos);
      Assert.Equal(embed.Mp4Url, detached.Source);
      Lifecycle(player, "OnDisappearing");
      Lifecycle(player, "OnAppearing");
      detached.Publish("Playing");
      var active = Assert.Single(player.GetVisualTreeDescendants().OfType<MediaElement>());
      Assert.NotSame(detached, active);
      active.Publish("Buffering");
      await handler.CheckNoPlayAsync(services.GetRequiredService<IProductSurfaceAnalytics>());
      active.Publish("Playing");
      active.Publish("Paused");
      active.Publish("Playing");
    }
    else Assert.Empty(videos);
    Assert.False(handler.Click.Task.IsCompleted);
    var open = Assert.Single(player.GetVisualTreeDescendants().OfType<Button>());
    Assert.Empty(launcher.Opened);
    open.SendClicked();
    Assert.Equal(embed.SourceUrl, Assert.Single(launcher.Opened));
    var activity = await handler.Click.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    if (direct)
    {
      var firstPlay = await handler.Play.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
      Assert.Equal(item, firstPlay.GetProperty("target_id").GetString());
      Assert.Equal("rss_feed_item", firstPlay.GetProperty("target_kind").GetString());
    }
    else Assert.False(handler.Play.Task.IsCompleted);
    Assert.Equal(direct ? 1 : 0, handler.PlayCount);
    Lifecycle(player, "OnDisappearing");
    Assert.Equal(item, activity.GetProperty("page_id").GetString());
    Assert.Equal("rss_feed_item", activity.GetProperty("page_kind").GetString());
    Assert.Equal("article_url", activity.GetProperty("target_kind").GetString());
    Assert.False(activity.TryGetProperty("target_id", out _));
  }

  [Fact]
  public async Task RssPlaybackReportsTheFirstPlayingNotificationFromTheXamlPlayer()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var key in new[] { "Headline", "Eyebrow", "Body", "Metadata" })
      app.Resources[key] = new Style(typeof(Label));
    var session = new SessionStore(new SessionSnapshot(new User("member", "ada")));
    var handler = new EventsHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var client = new VouchaApiClient(http);
    var analytics = new SessionProductSurfaceAnalytics(client, session);
    using var feed = new RecordingHandler(ApiFixtureLoader.LoadResponse("swift.integration.rss-feed-items.audio"));
    using var feedHttp = new HttpClient(feed) { BaseAddress = http.BaseAddress };
    var news = new ApiNewsFeedService(new VouchaApiClient(feedHttp));
    var episode = Assert.Single(await news.GetNewsFeedItemsAsync(NewsFeedScope.AllPodcasts, TestContext.Current.CancellationToken));
    Assert.Equal(new Uri("https://example.com/podcast-ep-1.mp3"), episode.MediaUrl);
    // Analytics accepts UUID targets, while the shared playback fixture uses a symbolic ID.
    var item = episode with { Id = "00000000-0000-7000-8000-000000000001" };
    using var page = new MediaPlaybackPage(item, client, session, locale, analytics);
    Lifecycle(page, "OnAppearing");
    var player = Assert.Single(page.GetVisualTreeDescendants().OfType<MediaElement>());
    Assert.Equal(item.MediaUrl, player.Source);
    player.Open();
    Lifecycle(page, "OnDisappearing");
    player.Publish("Playing");
    Lifecycle(page, "OnAppearing");
    player.Open();
    player.Publish("Buffering");
    await handler.CheckNoPlayAsync(analytics);
    player.Publish("Playing");
    player.Publish("Paused");
    player.Publish("Playing");
    var first = await handler.Play.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    Assert.Equal("rss_feed_item", first.GetProperty("target_kind").GetString());
    Assert.Equal(item.Id, first.GetProperty("target_id").GetString());
    Assert.Equal(1, handler.PlayCount);
    Lifecycle(page, "OnDisappearing");
  }

  private static void Lifecycle(ContentPage page, string name) =>
      page.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes)!.Invoke(page, null);

  private sealed class SourceLauncher : ILauncher
  {
    public List<Uri> Opened { get; } = [];
    public Task<bool> OpenAsync(Uri uri)
    {
      Opened.Add(uri);
      return Task.FromResult(true);
    }

    public Task<bool> CanOpenAsync(Uri uri) => throw new NotSupportedException();
    public Task<bool> TryOpenAsync(Uri uri) => throw new NotSupportedException();
    public Task<bool> OpenAsync(OpenFileRequest request) => throw new NotSupportedException();
  }

  private sealed class EventsHandler : HttpMessageHandler
  {
    private TaskCompletionSource? feedView;
    private int closeCount;
    public int CloseCount => Volatile.Read(ref closeCount);
    private int playCount;
    public int PlayCount => Volatile.Read(ref playCount);

    public async Task CheckNoPlayAsync(IProductSurfaceAnalytics analytics)
    {
      await WaitForFeedViewAsync(analytics);
      Assert.Equal(0, PlayCount);
    }

    public async Task WaitForFeedViewAsync(IProductSurfaceAnalytics analytics)
    {
      var next = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      Volatile.Write(ref feedView, next);
      analytics.RecordRssFeedView("00000000-0000-7000-8000-000000000002");
      await next.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    public TaskCompletionSource<JsonElement> Close { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<JsonElement> Open { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<JsonElement> Play { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<JsonElement> Click { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Post && request.RequestUri?.AbsolutePath == "/api/v1/events")
      {
        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        foreach (var entry in body.RootElement.GetProperty("events").EnumerateArray())
        {
          if (entry.GetProperty("type").GetString() != "close") continue;
          Interlocked.Increment(ref closeCount);
          Close.TrySetResult(entry.Clone());
        }
        var opens = body.RootElement.GetProperty("events").EnumerateArray()
            .Where(e => e.GetProperty("type").GetString() == "open").ToArray();
        if (opens.Length > 0) Open.TrySetResult(opens.Single().Clone());
        var plays = body.RootElement.GetProperty("events").EnumerateArray()
            .Where(e => e.GetProperty("type").GetString() == "play").ToArray();
        Interlocked.Add(ref playCount, plays.Length);
        if (body.RootElement.GetProperty("events").EnumerateArray()
            .Any(e => e.TryGetProperty("page_kind", out var kind) && kind.GetString() == "rss_feed"))
          Volatile.Read(ref feedView)?.TrySetResult();
        if (plays.Length > 0) Play.TrySetResult(plays.Single().Clone());
        var clicks = body.RootElement.GetProperty("events").EnumerateArray()
            .Where(e => e.GetProperty("type").GetString() == "click").ToArray();
        if (clicks.Length > 0) Click.TrySetResult(clicks.Single().Clone());
      }
      return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
    }
  }

  private sealed class SessionStore(SessionSnapshot current) : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current => current;
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }

  private sealed class DetailService(NewsFeedItem item) : IRssFeedItemDetailService, INewsReadService
  {
    public List<(string Id, bool Read)> Writes { get; } = [];
    public Task SetReadAsync(string itemId, bool read, CancellationToken cancellationToken = default)
    {
      Writes.Add((itemId, read));
      return Task.CompletedTask;
    }
    public NewsFeedItem Item { get; set; } = item;
    public Task<RssFeedItemDetail> FetchAsync(string itemId, NewsFeedItemKind kind, CancellationToken cancellationToken = default) =>
        Task.FromResult(new RssFeedItemDetail(Item, null));
  }
}
