using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.NewsFeeds;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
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
