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
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class RssFeedItemHackerNewsRenderedTests
{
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
        kind, HackerNewsReferences: references));
    var localization = new UiLocalization(locale);
    var page = new RssFeedItemDetailPage(service, services, "item", kind, localization, locale);
    var model = Assert.IsType<RssFeedItemDetailViewModel>(page.BindingContext);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var control = Assert.Single(page.GetVisualTreeDescendants().OfType<HackerNewsReferencesView>());
    Assert.True(control.ShowDetails);
    Assert.True(control.IsVisible);
    Assert.Equal(2, control.Children.OfType<Button>().Count());
    var english = Assert.IsType<Label>(control.Children[0]).Text;
    locale.ApplySavedLocale("es");
    Assert.NotEqual(english, Assert.IsType<Label>(control.Children[0]).Text);
    service.Item = service.Item with { HackerNewsReferences = null };
    await model.LoadAsync(TestContext.Current.CancellationToken);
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
    player.StartObservingVideo();
    player.VideoStateChanged("Buffering");
    Assert.False(handler.Play.Task.IsCompleted);
    player.VideoStateChanged("Playing");
    player.VideoStateChanged("Paused");
    player.VideoStateChanged("Playing");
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
    Assert.Equal(item, activity.GetProperty("page_id").GetString());
    Assert.Equal("rss_feed_item", activity.GetProperty("page_kind").GetString());
    Assert.Equal("article_url", activity.GetProperty("target_kind").GetString());
    Assert.False(activity.TryGetProperty("target_id", out _));
  }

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
    public TaskCompletionSource<JsonElement> Open { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<JsonElement> Play { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<JsonElement> Click { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Post && request.RequestUri?.AbsolutePath == "/api/v1/events")
      {
        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        var opens = body.RootElement.GetProperty("events").EnumerateArray()
            .Where(e => e.GetProperty("type").GetString() == "open").ToArray();
        if (opens.Length > 0) Open.TrySetResult(opens.Single().Clone());
        var plays = body.RootElement.GetProperty("events").EnumerateArray()
            .Where(e => e.GetProperty("type").GetString() == "play").ToArray();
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

  private sealed class DetailService(NewsFeedItem item) : IRssFeedItemDetailService
  {
    public NewsFeedItem Item { get; set; } = item;
    public Task<RssFeedItemDetail> FetchAsync(string itemId, NewsFeedItemKind kind, CancellationToken cancellationToken = default) =>
        Task.FromResult(new RssFeedItemDetail(Item, null));
  }
}
