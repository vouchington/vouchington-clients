using System.Net;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.NewsFeeds;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class ReaderViewportTests
{
  [Theory]
  [InlineData(0, -250, 50, 251, true)]
  [InlineData(0, 99, 50, 40, true)]
  [InlineData(0, 100, 50, 40, false)]
  [InlineData(0, -60, 50, 60, false)]
  [InlineData(-60, 0, 50, 50, false)]
  [InlineData(0, 20, 0, 40, false)]
  public void ChecksTheWholeCardAgainstBothAxes(int x, int y, int width, int height, bool expected) =>
      Assert.Equal(expected, ReaderIntersection.Overlaps(x, y, width, height, 100, 100));

  [Fact]
  public async Task PrefetchReuseRefreshPaginationAndViewerChangeUseDisplayedPositions()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    using var handler = new Events();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var session = new ConfirmationSessionStore();
    var signals = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), session);
    var first = new Row("00000000-0000-7000-8000-000000000001");
    var second = new Row("00000000-0000-7000-8000-000000000002");
    var query = new ReaderContext(new("topics"), "private search");
    var list = new CollectionView { ItemsSource = new[] { first, second } };
    var card = new Border { BindingContext = second };
    var visible = false;
    var tracker = new ReaderViewport(new ContentPage { Content = list }, list, signals, () => query,
        item => ((Row)item).Id, (_, _) => visible);
    tracker.SetActive(true);
    tracker.Track(card);
    tracker.Measure();
    visible = true;
    tracker.Measure();
    tracker.Measure();
    await handler.Next(second, 1);

    query = new(new("topics"), "private search");
    list.ItemsSource = new[] { second, first };
    tracker.Measure();
    card.BindingContext = first;
    tracker.Measure();
    await handler.Next(first, 1);

    tracker.SetActive(false);
    query = new(new("topics"), "another search");
    list.ItemsSource = new[] { first };
    tracker.Measure();
    tracker.SetActive(true);
    tracker.Measure();
    await handler.Next(first, 0);
    session.Change("someone-else");
    card.BindingContext = second;
    tracker.Measure();
    list.ItemsSource = new[] { first, second };
    tracker.Measure();
    await handler.Next(second, 1);
  }

  [Fact]
  public async Task ACardMustIntersectBothTheInnerListAndItsScrollContainer()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    using var handler = new Events();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var session = new ConfirmationSessionStore();
    var signals = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), session);
    var first = new Row("00000000-0000-7000-8000-000000000001");
    var second = new Row("00000000-0000-7000-8000-000000000002");
    var list = new VerticalStackLayout();
    var outer = new ScrollView { Content = list };
    var card = new Border { BindingContext = first };
    list.Children.Add(card);
    var clipped = true;
    var tracker = new ReaderViewport(new ContentPage { Content = outer }, list,
        () => new[] { first, second }, signals, () => new(new("topic_posts", first.Id), "order"),
        item => ((Row)item).Id, (_, parent) => parent == list || !clipped, outer);
    tracker.SetActive(true);
    tracker.Track(card);
    tracker.Measure();
    list.IsVisible = false;
    clipped = false;
    tracker.Measure();
    card.BindingContext = second;
    list.IsVisible = true;
    tracker.Measure();
    await handler.Next(second, 1);
    card.BindingContext = first;
    tracker.Measure();
    await handler.Next(first, 0);
  }

  [Fact]
  public async Task RelatedArticlesUseDisplayedPositionsOnlyWhileExpanded()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    using var handler = new Events();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var signals = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), new ConfirmationSessionStore());
    var peer = Article(2);
    var group = new StoryRelatedArticles("story", Article(1).Id, [Article(4) with { IsHidden = true }, peer],
        new(null, false, null), UiLocalization.English);
    var lead = Article(1) with { StoryArticles = group };
    var next = Article(3);
    var list = new CollectionView { ItemsSource = new[] { lead, next } };
    var card = new Border { BindingContext = peer };
    var tracker = NewsReaderViewport.Attach(new ContentPage { Content = list }, list, signals,
        () => new(new("news"), "news"), (_, _) => true);
    tracker.SetActive(true);
    tracker.Track(card);
    tracker.Measure();
    card.BindingContext = lead;
    tracker.Measure();
    await handler.Next(new(lead.Id), 0);
    card.BindingContext = peer;
    group.IsExpanded = true;
    tracker.Measure();
    await handler.Next(new(peer.Id), 1);
    group.IsExpanded = false;
    group.IsExpanded = true;
    tracker.Measure();
    card.BindingContext = next;
    tracker.Measure();
    await handler.Next(new(next.Id), 2);

    var later = Article(5);
    list.ItemsSource = new[] { lead, later };
    group.IsExpanded = false;
    card.BindingContext = later;
    tracker.Measure();
    await handler.Next(new(later.Id), 1);

    var replacement = Article(6);
    list.ItemsSource = new[] { replacement };
    card.BindingContext = replacement;
    tracker.Measure();
    await handler.Next(new(replacement.Id), 0);

    static NewsFeedItem Article(int number) =>
        new($"00000000-0000-7000-8000-{number:D12}", "Title", "Source", "", null, DateTimeOffset.UnixEpoch);
  }

  [Fact]
  public async Task ClearingTheCommunityWhileReloadingDoesNotCountTheSamePostAgain()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    using var handler = new Events();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var signals = new SessionProductSurfaceAnalytics(new VouchaApiClient(http), new ConfirmationSessionStore());
    var first = new Row("00000000-0000-7000-8000-000000000001");
    var second = new Row("00000000-0000-7000-8000-000000000002");
    var list = new CollectionView { ItemsSource = new[] { first } };
    var card = new Border { BindingContext = first };
    var community = new ReaderList("community_posts", "00000000-0000-7000-8000-000000000003");
    ReaderContext? displayed = new(community, "posts");
    var tracker = new ReaderViewport(new ContentPage { Content = list }, list, signals,
        () => displayed, item => ((Row)item).Id, (_, _) => true);
    tracker.SetActive(true);
    tracker.Track(card);
    tracker.Measure();
    await handler.Next(first, 0);

    displayed = null;
    list.ItemsSource = Array.Empty<Row>();
    displayed = new(community, "posts");
    list.ItemsSource = new[] { first, second };
    tracker.Measure();
    card.BindingContext = second;
    tracker.Measure();
    await handler.Next(second, 1);
  }

  private sealed record Row(string Id);

  private sealed class Events : HttpMessageHandler
  {
    private readonly Channel<string> responses = Channel.CreateUnbounded<string>();

    public async Task Next(Row row, int position)
    {
      var token = TestContext.Current.CancellationToken;
      var json = await responses.Reader.ReadAsync(token).AsTask().WaitAsync(TimeSpan.FromSeconds(5), token);
      Assert.DoesNotContain("search", json);
      using var doc = JsonDocument.Parse(json);
      var item = Assert.Single(doc.RootElement.GetProperty("events").EnumerateArray());
      Assert.Equal(row.Id, item.GetProperty("item_id").GetString());
      Assert.Equal(position, item.GetProperty("position").GetInt32());
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      responses.Writer.TryWrite(await request.Content!.ReadAsStringAsync(cancellationToken));
      return new HttpResponseMessage(HttpStatusCode.NoContent);
    }
  }
}
