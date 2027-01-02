using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.NewsFeeds;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed class ReaderPageSettingsTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Fact]
  public async Task NewsReadsLimitsOnceAndKeepsTheCursorWhenSwitchingModes()
  {
    var handler = new RecordingHandler([
        new("""{"reader":{"empty_page_limit":2,"compact_page_size":17,"inline_page_size":7}}"""),
        Empty("a"), Empty("b"), Empty("c"), Empty("d")]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(client));
    model.UseReaderLimits(client);
    await model.LoadAsync(Token);
    Assert.True(model.HasMore);
    Assert.False(model.CanAutomaticallyLoadMore);
    Assert.Equal(3, handler.Requests.Count);
    model.InlineReading = true;
    await model.LoadMoreAsync(Token);
    Assert.True(model.HasMore);
    Assert.False(model.CanAutomaticallyLoadMore);
    const string path = "/api/v1/feeds/rss_feed_items/any?";
    Assert.Equal([
        "/api/v1/content-limits",
        path + "limit=17&media_type=article",
        path + "after=a&limit=17&media_type=article",
        path + "after=b&limit=7&media_type=article",
        path + "after=c&limit=7&media_type=article"
    ], handler.Requests.Select(request => request.PathAndQuery));
  }

  [Fact]
  public async Task NullReaderFieldsLeaveOtherLimitsIntact()
  {
    var handler = new RecordingHandler([
        new("""{"reader":{"empty_page_limit":2,"compact_page_size":17,"inline_page_size":7,"read_delay_ms":null}}"""),
        new("""{"reader":{"empty_page_limit":null,"compact_page_size":17,"inline_page_size":null}}""")]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    var settings = await ReaderPageSettings.LoadAsync(client, Token);
    Assert.Equal(2, settings.EmptyPageLimit);
    Assert.Equal(17, settings.PageSize(false));
    Assert.Equal(7, settings.PageSize(true));

    var partial = await ReaderPageSettings.LoadAsync(client, Token);
    Assert.Equal(5, partial.EmptyPageLimit);
    Assert.Equal(17, partial.PageSize(false));
    Assert.Equal(10, partial.PageSize(true));
  }

  [Fact]
  public async Task BadOrUnavailableSettingsUsePerFieldFallbacks()
  {
    var handler = new RecordingHandler([
        new("""{"reader":{"empty_page_limit":11,"compact_page_size":101,"inline_page_size":7}}"""),
        new("{}", HttpStatusCode.ServiceUnavailable)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    var settings = await ReaderPageSettings.LoadAsync(client, Token);
    Assert.Equal(5, settings.EmptyPageLimit);
    Assert.Equal(25, settings.PageSize(false));
    Assert.Equal(7, settings.PageSize(true));
    var fallback = await ReaderPageSettings.LoadAsync(client, Token);
    Assert.Equal(5, fallback.EmptyPageLimit);
    Assert.Equal(25, fallback.PageSize(false));
    Assert.Equal(10, fallback.PageSize(true));
  }

  private static RecordedResponse Empty(string cursor) =>
      new($$$"""{"results":[],"page_info":{"has_next_page":true,"end_cursor":"{{{cursor}}}"},"rss_feed_items":{}}""");
}
