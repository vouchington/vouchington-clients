using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Voucha.Client.Core.Analytics;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.NewsFeeds;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
  [Fact]
  public async Task NewsFeedSwitcherShowsTheLinkedFeedAndLoadsTheChosenOne()
  {
    PrepareHackerNewsFilters();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(locale);
    using var copy = UiCopy.PushLocalization(localization);
    var handler = new NewsFeedHandler();
    var client = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(client, localization), NewsFeedKind.Podcasts,
        null, localization: localization, localeController: locale);
    var signals = new CapturedFilters();
    using var services = new ServiceCollection().AddSingleton<IProductSurfaceAnalytics>(signals).BuildServiceProvider();
    var page = new NewsFeedsPage(model, new AccountSession(), services, Recovery(locale));
    var picker = Assert.Single(VisualTreeElements.Descendants<Picker>(page), view => view.AutomationId == "news-feed-picker");

    await ActAndLoadAsync(() => _ = page.SelectScopeAsync(NewsFeedScope.PeoplePodcasts), model, () => model.IsLoading);

    Assert.True(picker.IsVisible);
    Assert.Equal(["Following", "Topics", "People"], picker.ItemsSource.Cast<string>());
    Assert.Equal("People", picker.SelectedItem);
    Assert.Equal(localization.Localize(UiMessageKey.ExtractedFeedFeedSubFilterTabsFeedFilters57702fa5),
        SemanticProperties.GetDescription(picker));

    Assert.Empty(signals.Filters);
    await ActAndLoadAsync(() => picker.SelectedIndex = 1, model, () => model.IsLoading);

    Assert.Equal(NewsFeedScope.TopicsPodcasts, model.SelectedScope);
    Assert.StartsWith("/api/v1/feeds/rss_feed_items/follow_topics?", handler.Paths[^1], StringComparison.Ordinal);

    locale.ApplySavedLocale("es");

    Assert.Equal(model.ItemFeedLabels, picker.ItemsSource.Cast<string>());
    Assert.Equal(1, picker.SelectedIndex);

    await model.SelectScopeAsync(NewsFeedScope.AllPodcasts, TestContext.Current.CancellationToken);

    Assert.Single(signals.Filters);
    Assert.False(picker.IsVisible);
  }

  [Fact]
  public async Task CommunityNewsUsesOnlyTheFollowedCommunityFeed()
  {
    PrepareHackerNewsFilters();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(locale);
    using var copy = UiCopy.PushLocalization(localization);
    using var handler = new NewsFeedHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new VouchaApiClient(http), localization),
        NewsFeedKind.News, null, localization: localization, localeController: locale);
    using var services = new ServiceCollection().BuildServiceProvider();
    var page = new NewsFeedsPage(model, new AccountSession(), services, Recovery(locale));
    var picker = Assert.Single(VisualTreeElements.Descendants<Picker>(page), view => view.AutomationId == "news-feed-picker");
    await ActAndLoadAsync(() => _ = page.SelectScopeAsync(NewsFeedScope.YourFeed), model, () => model.IsLoading);
    await ActAndLoadAsync(() => picker.SelectedIndex = 3, model, () => model.IsLoading);
    Assert.Equal("Communities", picker.SelectedItem);
    Assert.Equal(NewsFeedScope.CommunitiesFeed, model.SelectedScope);
    Assert.StartsWith("/api/v1/feeds/rss_feed_items/follow_communities?", handler.Paths[^1], StringComparison.Ordinal);
    Assert.Equal(localization.Localize(UiMessageKey.SharedFeedEmptyFollowCommunities), model.EmptyFeedDescription);
    locale.ApplySavedLocale("fr");
    Assert.Equal(localization.Localize(UiMessageKey.SharedFeedEmptyFollowCommunities), model.EmptyFeedDescription);
  }

  internal sealed class CapturedFilters : IProductSurfaceAnalytics
  {
    public List<ReaderFilter> Filters { get; } = [];
    public void RecordFilter(ReaderFilter filter) => Filters.Add(filter);
    public Action<string>? PrepareEntityVisit(EntityPage page) => null;
    public void RecordLandingPageVisit(string landingPageId) => throw new NotSupportedException();
    public void RecordLandingPageClick(string landingPageId, LandingPageClickSignal signal) => throw new NotSupportedException();
    public void RecordRssFeedView(string rssFeedId) => throw new NotSupportedException();
    public void RecordRssFeedItemView(string itemId) => throw new NotSupportedException();
    public Action? PrepareItemOpen(string itemId) => null;
    public Action? PrepareItemButtonClose(string itemId) => null;
    public PlaybackObservation? ObservePlayback(string targetKind, string targetId) => throw new NotSupportedException();
    public void RecordReaderClick(ReaderClick click, Uri destination) => throw new NotSupportedException();
  }

  private sealed class NewsFeedHandler(bool article = false) : HttpMessageHandler
  {
    public List<string> Paths { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Paths.Add(request.RequestUri!.PathAndQuery);
      // Complete off the caller's stack so the page observes a real load, as it does on a device.
      await Task.Yield();
      return new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent(article
            ? """{"results":[{"id":"a"}],"rss_feed_items":{"a":{"id":"a"}},"page_info":{"has_next_page":false}}"""
            : """{"results":[],"rss_feed_items":{},"page_info":{"has_next_page":false}}"""),
      };
    }
  }
}
