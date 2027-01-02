using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public abstract record ReadingCardEntities
{
  [JsonPropertyName("bookmark_batch_limit")] public int? BookmarkBatchLimit { get; init; }
  [JsonPropertyName("post_link_embeds")] public IReadOnlyDictionary<string, UrlEmbed>? PostLinkEmbeds { get; init; }
  [JsonPropertyName("rss_feed_items")] public IReadOnlyDictionary<string, RssFeedItem>? RssFeedItems { get; init; }
  [JsonPropertyName("posts")] public IReadOnlyDictionary<string, Post>? Posts { get; init; }
  [JsonPropertyName("bookmarks")] public IReadOnlyDictionary<string, BookmarkPredicates>? Bookmarks { get; init; }
  [JsonPropertyName("rss_feed_bookmarks")] public IReadOnlyDictionary<string, BookmarkPredicates>? RssFeedBookmarks { get; init; }
  [JsonPropertyName("rss_feed_item_embeds")] public IReadOnlyDictionary<string, UrlEmbed>? RssFeedItemEmbeds { get; init; }
  [JsonPropertyName("rss_feed_item_elections")] public IReadOnlyDictionary<string, RssFeedItemElection>? RssFeedItemElections { get; init; }
  [JsonPropertyName("rss_feed_item_content_html")] public IReadOnlyDictionary<string, string>? RssFeedItemContentHtml { get; init; }
  [JsonPropertyName("rss_feed_item_thumbnail_url")] public IReadOnlyDictionary<string, string>? RssFeedItemThumbnailUrl { get; init; }
  [JsonPropertyName("rss_feed_item_hacker_news_references")] public IReadOnlyDictionary<string, HackerNewsReferences>? RssFeedItemHackerNewsReferences { get; init; }
  [JsonPropertyName("related_posts_by_url_id")] public IReadOnlyDictionary<string, IReadOnlyList<string>>? RelatedPostsByUrlId { get; init; }
  [JsonPropertyName("post_elections")] public IReadOnlyDictionary<string, PostElection>? PostElections { get; init; }
  [JsonPropertyName("post_hacker_news_references")] public IReadOnlyDictionary<string, HackerNewsReferences>? PostHackerNewsReferences { get; init; }
  [JsonPropertyName("posts_metrics")] public IReadOnlyDictionary<string, PostMetrics>? PostsMetrics { get; init; }
  [JsonPropertyName("election_votes")] public IReadOnlyDictionary<string, ElectionVote>? ElectionVotes { get; init; }
  [JsonPropertyName("communities")] public IReadOnlyDictionary<string, Community>? Communities { get; init; }
}
