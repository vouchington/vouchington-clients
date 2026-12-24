using System.Net;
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
    var page = new NewsFeedsPage(model, new AccountSession(), null!, Recovery(locale));
    var picker = Assert.Single(VisualTreeElements.Descendants<Picker>(page), view => view.AutomationId == "news-feed-picker");

    await ActAndLoadAsync(() => _ = page.SelectScopeAsync(NewsFeedScope.PeoplePodcasts), model, () => model.IsLoading);

    Assert.True(picker.IsVisible);
    Assert.Equal(["Following", "Topics", "People"], picker.ItemsSource.Cast<string>());
    Assert.Equal("People", picker.SelectedItem);
    Assert.Equal(localization.Localize(UiMessageKey.ExtractedFeedFeedSubFilterTabsFeedFilters57702fa5),
        SemanticProperties.GetDescription(picker));

    await ActAndLoadAsync(() => picker.SelectedIndex = 1, model, () => model.IsLoading);

    Assert.Equal(NewsFeedScope.TopicsPodcasts, model.SelectedScope);
    Assert.StartsWith("/api/v1/feeds/rss_feed_items/follow_topics?", handler.Paths[^1], StringComparison.Ordinal);

    locale.ApplySavedLocale("es");

    Assert.Equal(model.ItemFeedLabels, picker.ItemsSource.Cast<string>());
    Assert.Equal(1, picker.SelectedIndex);

    await model.SelectScopeAsync(NewsFeedScope.AllPodcasts, TestContext.Current.CancellationToken);

    Assert.False(picker.IsVisible);
  }

  private sealed class NewsFeedHandler : HttpMessageHandler
  {
    public List<string> Paths { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Paths.Add(request.RequestUri!.PathAndQuery);
      // Complete off the caller's stack so the page observes a real load, as it does on a device.
      await Task.Yield();
      return new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent("""{"results":[],"rss_feed_items":{},"page_info":{"has_next_page":false}}"""),
      };
    }
  }
}
