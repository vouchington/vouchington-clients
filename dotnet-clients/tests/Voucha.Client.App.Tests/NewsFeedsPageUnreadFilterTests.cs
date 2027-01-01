using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.NewsFeeds;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
  [Fact]
  public void WindowsPanAndScrollbarRequireUserInputAtTheArticleBoundary()
  {
    PrepareHackerNewsFilters();
    var input = new WindowsReadingGesture();
    var marker = new NewsArticleBody();
    bool Cross(double offset, long time)
    {
      Assert.False(marker.Crossed(15, -20, 400, false));
      return marker.Crossed(-5, 20, 400, input.Consume(offset, time));
    }

    Assert.False(Cross(100, 1));
    input.Panning = true;
    Assert.True(Cross(120, 2));
    Assert.True(Cross(140, 1200));
    input.Panning = false;
    Assert.False(Cross(160, 1201));

    input.TrackBar(180, 1300);
    Assert.True(Cross(180, 1301));
    Assert.False(Cross(180, 1302));
    input.TrackBar(200, 1400);
    Assert.False(Cross(220, 1401));
    input.TrackBar(240, 1500);
    Assert.False(Cross(240, 2500));
    input.Panning = true;
    input.TrackBar(260, 2600);
    input.Reset();
    Assert.False(Cross(260, 2601));
  }

  [Fact]
  public void PrimaryArticleKeepsOneEndMarkerAcrossCompactAndNativeHtmlContent()
  {
    PrepareHackerNewsFilters();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var copy = UiCopy.PushLocalization(new UiLocalization(locale));
    using var model = new NewsFeedsViewModel(Proxy<INewsFeedService>(), NewsFeedKind.News, NewsFeedScope.AllNews);
    var page = new NewsFeedsPage(model, new FilterSession(true), null!, Recovery(locale));
    var binding = Assert.IsType<NewsFeedsPageBinding>(page.BindingContext);
    var item = new NewsFeedItem("post", "Title", "Source", "Brief", null, DateTimeOffset.UnixEpoch)
    {
      InlineHtml = """<p>First</p><p><a href="https://example.org/story">Read on</a></p><img src="https://example.org/image.jpg" alt="A view"><script>bad()</script>""",
    };
    var card = Assert.IsAssignableFrom<View>(page.FindByName<CollectionView>("FeedItemsView").ItemTemplate.CreateContent());
    card.BindingContext = item;
    var marker = Assert.Single(VisualTreeElements.Descendants<NewsArticleBody>(card));
    Assert.Same(binding, marker.Reader);
    Assert.Equal("Brief", Assert.IsType<Label>(marker.Content).Text);
    Assert.False(marker.Crossed(12, 1, 400, true));

    // A detached MAUI template has no platform Loaded event.
    binding.Markers.Add(marker);
    binding.InlineReading = true;
    Assert.Same(marker, Assert.Single(VisualTreeElements.Descendants<NewsArticleBody>(card)));
    Assert.False(marker.Crossed(-8, 20, 400, true));
    var html = Assert.IsType<NativeHtmlContentView>(marker.Content);
    var blocks = Assert.IsType<VerticalStackLayout>(html.Content);
    Assert.Equal(3, blocks.Children.Count);
    Assert.Equal("A view", Assert.IsType<Label>(blocks.Children[2]).Text);
    Assert.Equal("First", Assert.Single(Assert.IsType<Label>(blocks.Children[0]).FormattedText.Spans).Text);
    var link = Assert.Single(Assert.IsType<Label>(blocks.Children[1]).FormattedText.Spans);
    Assert.Equal("Read on", link.Text);
    Assert.Single(link.GestureRecognizers);

    card.BindingContext = item with { InlineHtml = null, Summary = "Another summary" };
    Assert.Equal("Another summary", Assert.IsType<Label>(marker.Content).Text);
    card.BindingContext = item;
    binding.InlineReading = false;
    Assert.Equal("Brief", Assert.IsType<Label>(marker.Content).Text);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task NewsUnreadControlRequiresViewerAndItemScope(bool authenticated)
  {
    PrepareHackerNewsFilters();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(locale);
    using var copy = UiCopy.PushLocalization(localization);
    var handler = new NewsFeedHandler(article: true);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new VouchaApiClient(http), localization),
        NewsFeedKind.News, null, localization: localization, localeController: locale);
    using var services = new ServiceCollection().BuildServiceProvider();
    var page = new NewsFeedsPage(model, new FilterSession(authenticated), services, Recovery(locale));
    var checkbox = Assert.Single(VisualTreeElements.Descendants<CheckBox>(page), control => control.AutomationId == "news-unread-only");

    await page.SelectScopeAsync(NewsFeedScope.AllNews);

    Assert.Equal(authenticated, checkbox.IsVisible);
    Assert.False(checkbox.IsChecked);
    var tail = page.FindByName<BoxView>("ReadingTail");
    var feed = page.FindByName<CollectionView>("FeedItemsView");
    Assert.False(tail.IsVisible);
    var binding = Assert.IsType<NewsFeedsPageBinding>(page.BindingContext);
    binding.InlineReading = true;
    Assert.True(tail.IsVisible);
    Assert.Equal(feed.Height, tail.HeightRequest);
    binding.InlineReading = false;
    Assert.False(tail.IsVisible);
    Assert.DoesNotContain("read=", Assert.Single(handler.Paths), StringComparison.Ordinal);
    if (!authenticated) return;
    Assert.Equal("Unread only", SemanticProperties.GetDescription(checkbox));
    await ActAndLoadAsync(() => checkbox.IsChecked = true, model, () => model.IsLoading);
    Assert.True(checkbox.IsChecked);
    Assert.Contains("read=false", handler.Paths[^1], StringComparison.Ordinal);
    locale.ApplySavedLocale("es");
    Assert.Equal("Solo sin leer", SemanticProperties.GetDescription(checkbox));
    Assert.Equal(2, handler.Paths.Count);

    await page.SelectScopeAsync(NewsFeedScope.AllSources);
    Assert.False(checkbox.IsVisible);
    Assert.DoesNotContain("read=", handler.Paths[^1], StringComparison.Ordinal);
    await page.SelectScopeAsync(NewsFeedScope.TopicsFeed);
    Assert.True(checkbox.IsVisible);
    Assert.True(checkbox.IsChecked);
    Assert.Contains("read=false", handler.Paths[^1], StringComparison.Ordinal);
    await ActAndLoadAsync(() => checkbox.IsChecked = false, model, () => model.IsLoading);
    Assert.DoesNotContain("read=", handler.Paths[^1], StringComparison.Ordinal);
    Assert.Equal(5, handler.Paths.Count);
  }
}
