using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.NewsFeeds;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed class FeedItemDescriptionTests
{
  private const string ListFixture = "native.rss-feed-items.hacker-news.list";
  private const string DetailFixture = "native.rss-feed-item.detail.default";

  [Fact]
  public async Task ListItemsShowTheProducerDescription()
  {
    var service = Service(ApiFixtureLoader.LoadResponse(ListFixture));

    var item = Assert.Single(await service.GetNewsFeedItemsAsync(
        NewsFeedScope.AllNews, TestContext.Current.CancellationToken));

    Assert.Equal("A short snippet", item.Summary);
  }

  [Fact]
  public async Task ArticleWithoutHtmlFallsBackToTheProducerDescription()
  {
    var response = JsonNode.Parse(ApiFixtureLoader.LoadResponse(DetailFixture))!;
    response["content_html"] = null;

    var viewModel = await LoadArticle(response.ToJsonString());

    var block = Assert.Single(NativeHtmlRenderer.Parse(
        viewModel.Detail?.ContentHtml, viewModel.ExternalContentSummary).Blocks);
    Assert.Equal("A short snippet", Assert.Single(block.Inlines).Text);
  }

  [Fact]
  public async Task ArticleWithoutHtmlOrDescriptionShowsNoBody()
  {
    var response = JsonNode.Parse(ApiFixtureLoader.LoadResponse(DetailFixture))!;
    response["content_html"] = null;
    response["rss_feed_item"]!["data"]!.AsObject().Remove("description");

    var viewModel = await LoadArticle(response.ToJsonString());

    Assert.Empty(viewModel.ExternalContentSummary!);
    Assert.Empty(NativeHtmlRenderer.Parse(
        viewModel.Detail?.ContentHtml, viewModel.ExternalContentSummary).Blocks);
  }

  [Theory]
  [InlineData("Use Array<T> & the <p> tag when a < b")]
  [InlineData("First line\nSecond line")]
  [InlineData("AT&amp;T")]
  public void PlainTextIsShownAsItIs(string description) =>
      Assert.Equal(description, FeedDescriptionText.Plain(description));

  [Fact]
  public void FeedHtmlFromAnOlderServerIsReducedToItsWords()
  {
    const string html = """<p>Fish &amp; <a href="https://example.com">chips</a><br>today</p><img src="x.png">""";

    Assert.Equal("Fish & chips today", FeedDescriptionText.Plain(html));
  }

  [Theory]
  [InlineData("""<p><img src="x.png">Story</p>""", "Story")]
  [InlineData("""<p><a href="x"><img src="x.png" alt="logo"></a>Story</p>""", "Story")]
  [InlineData("""<p>Read <a href="x">this</a>.</p>""", "Read this.")]
  [InlineData("""See <a href="u">docs</a>.""", "See docs.")]
  [InlineData("<p><em>un</em>believable</p>", "unbelievable")]
  [InlineData("<p>One</p><p>Two</p><ul><li>Three</li><li>Four</li></ul>", "One Two Three Four")]
  public void FeedHtmlKeepsTheSpacingOfItsText(string html, string expected) =>
      Assert.Equal(expected, FeedDescriptionText.Plain(html));

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("  \n ")]
  [InlineData("""<img src="x.png">""")]
  [InlineData("""<p><img src="x.png"></p>""")]
  [InlineData("""<a href="x"><img src="x.png"></a>""")]
  [InlineData("<script>alert(1)</script><br>")]
  public void BlankDescriptionsAreAbsent(string? description) =>
      Assert.Null(FeedDescriptionText.Plain(description));

  [Fact]
  public async Task CommunityNewsFromAnUntitledSourceShowsTheDescription()
  {
    var news = JsonNode.Parse(ApiFixtureLoader.LoadResponse("web.communities.news.default"))!;
    var item = news["rss_feed_items"]!["item-1"]!;
    item["rss_feed"]!["title"] = null;
    news["results"] = JsonNode.Parse("""[{ "__entity_type": "rss_feed_item", "entity_id": "item-1" }]""");
    var handler = new RecordingHandler([
        new RecordedResponse(ApiFixtureLoader.LoadResponse("web.communities.show.default")),
        new RecordedResponse(ApiFixtureLoader.LoadResponse("web.communities.members.default")),
        new RecordedResponse(ApiFixtureLoader.LoadResponse("web.communities.posts.default")),
        new RecordedResponse(ApiFixtureLoader.LoadResponse("web.communities.list-items.counts.default")),
        new RecordedResponse(news.ToJsonString()),
    ]);
    var viewModel = new CommunityDetailViewModel(new ApiCommunitiesService(Client(handler)));

    await viewModel.LoadSurfaceAsync(
        "community-1", CommunityDetailSurfaceSection.News, TestContext.Current.CancellationToken);

    Assert.Equal(item["data"]!["description"]!.GetValue<string>(), Assert.Single(viewModel.News).Detail);
  }

  private static async Task<RssFeedItemDetailViewModel> LoadArticle(string response)
  {
    var viewModel = new RssFeedItemDetailViewModel(
        Service(response), "00000000-0000-7000-8000-000000007886", NewsFeedItemKind.Article);
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    return viewModel;
  }

  private static ApiNewsFeedService Service(string response) => new(Client(new RecordingHandler(response)));

  private static VouchaApiClient Client(HttpMessageHandler handler) =>
      new(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });
}
