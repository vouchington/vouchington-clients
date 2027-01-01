using Voucha.Client.Core.Api;
using Voucha.Client.Core.NewsFeeds;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed class ApiNewsFeedServiceDeliveryIdentityTests
{
  [Fact]
  public async Task GetNewsFeedItemsAsyncKeepsDistinctDeliveriesAndOneStoryPrimary()
  {
    var handler = new RecordingHandler(DistinctDeliveryRssFeedItemsJson);
    var service = new ApiNewsFeedService(new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") }));

    var items = await service.GetNewsFeedItemsAsync(
        NewsFeedScope.AllNews,
        TestContext.Current.CancellationToken);

    Assert.Equal(["direct", "share-A", "share-B"], items.Select(item => item.FeedRowId));
    Assert.Equal(["item-X", "item-X", "item-X"], items.Select(item => item.Id));
    Assert.All(items, item => Assert.Equal("Shared article", item.Title));
    Assert.All(items, item => Assert.Equal("Seen on Hacker News · 1 · Mentioned · 2", item.HackerNews.Summary));
    Assert.Equal([null, "Shared by alice", "Shared by bob"], items.Select(item => item.ShareByline));
    Assert.Equal([null, "First note", "<em>Second</em>"], items.Select(item => item.ShareNote));
    Assert.Equal([false, true, true], items.Select(item => item.HasShareByline));
    Assert.Equal([false, true, true], items.Select(item => item.HasShareNote));
    Assert.Equal([null, "share-A", "share-B"], items.Select(item => item.ReportTarget?.DeliveryId));
    Assert.Equal([null, "a", "b"], items.Select(item => item.ReportTarget?.SenderId));
    Assert.Equal("story-1", items[0].StoryId);
    Assert.Equal("peer-1", Assert.Single(items[0].StoryArticles!.Items).Id);
    Assert.All(items.Skip(1), item => Assert.Null(item.StoryId));
  }

  [Theory]
  [InlineData("null")]
  [InlineData("{}")]
  [InlineData("""{"a":{"id":"a","username":" "}}""")]
  [InlineData("""{"a":{"id":"other","username":"wrong"}}""")]
  public async Task NoteIsWithheldUnlessTheDeliveryHasANamedSharer(string users)
  {
    var json = $$"""
        {"results":[{"id":"delivery","entity_id":"post","delivery_type":"share","shared_by_id":"a","note":"hidden"}],
         "page_info":{"has_next_page":false}, "users":{{users}},
         "rss_feed_items":{"post":{"id":"post"} } }
        """;
    using var handler = new RecordingHandler(json);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var service = new ApiNewsFeedService(new VouchaApiClient(http));
    var item = Assert.Single(await service.GetNewsFeedItemsAsync(NewsFeedScope.YourFeed, TestContext.Current.CancellationToken));
    Assert.Null(item.ShareByline);
    Assert.Null(item.ShareNote);
  }

  private const string DistinctDeliveryRssFeedItemsJson = """
      {
        "results": [
          {
            "id": "direct", "shared_by_id": "a", "note": "hidden",
            "entity_id": "item-X",
            "story_id": "story-1",
            "delivery_type": "direct"
          },
          {
            "id": "share-A", "shared_by_id": "a", "note": "First note",
            "entity_id": "item-X",
            "story_id": "story-1",
            "delivery_type": "share"
          },
          {
            "id": "share-B", "shared_by_id": "b", "note": "<em>Second</em>",
            "entity_id": "item-X",
            "delivery_type": "share"
          },
          {
            "id": "direct-Y",
            "entity_id": "item-Y",
            "story_id": "story-1",
            "delivery_type": "direct"
          }
        ],
        "users": {"a":{"id":"a","username":"alice"}, "b":{"id":"b","username":"bob"}},
        "page_info": { "has_next_page": false },
        "story_member_pages": {
          "story-1": {
            "item_ids": ["peer-1"],
            "page_info": { "has_next_page": false, "end_cursor": null }
          }
        },
        "rss_feed_item_hacker_news_references": {"item-X":{"story_count":1,"comment_count":2}},
        "rss_feed_items": {
          "item-X": {
            "id": "item-X",
            "data": { "title": "Shared article" },
            "published_at": "2026-06-28T10:00:00Z"
          },
          "item-Y": {
            "id": "item-Y",
            "data": { "title": "Other article" },
            "published_at": "2026-06-28T10:00:00Z"
          },
          "peer-1": {
            "id": "peer-1",
            "data": { "title": "Peer" },
            "published_at": "2026-06-28T10:00:00Z"
          }
        }
      }
      """;
}
