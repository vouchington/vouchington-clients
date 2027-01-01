using System.Text.Json;
using Voucha.Client.Core.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed class EmbeddedPostFeedTests
{
  [Fact]
  public void FeedItemPreservesCategoryObjects()
  {
    var feed = JsonSerializer.Deserialize<RssFeedItem>(
        """{"id":"item","rss_feed":{"id":"feed","title":"News","feed_type":"rss"},"categories":[{"category_text":"Science"}]}""",
        VouchaApiJson.Options);
    var withoutCategories = feed! with { Categories = null };
    Assert.Null(withoutCategories.Categories);
    Assert.Equal("Science", Assert.Single(feed!.Categories!).CategoryText);
  }

  [Fact]
  public void CommunityPagePreservesHackerNewsCountsByPost()
  {
    var page = JsonSerializer.Deserialize<CommunityPostsResponse>(
        """
        {
          "results": [], "page_info": {"end_cursor":null,"has_next_page":false,"start_cursor":null},
          "posts": {}, "posts_metrics": {}, "communities": {},
          "post_hacker_news_references": {"post":{"comment_count":3,"story_count":1}}
        }
        """,
        VouchaApiJson.Options);
    var withoutReferences = page! with { PostHackerNewsReferences = null };
    Assert.Null(withoutReferences.PostHackerNewsReferences);
    var references = page!.PostHackerNewsReferences!["post"];
    Assert.Equal(3, references.CommentCount);
    Assert.Equal(1, references.StoryCount);
  }
}
