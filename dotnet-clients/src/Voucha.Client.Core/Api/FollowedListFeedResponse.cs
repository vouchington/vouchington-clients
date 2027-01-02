using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record FollowedListEntry(
    [property: JsonPropertyName("__entity_type")] string EntityType,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("list_id")] string ListId,
    [property: JsonPropertyName("list_name")] string ListName,
    [property: JsonPropertyName("item_type")] string ItemType,
    [property: JsonPropertyName("entity_id")] string EntityId,
    [property: JsonPropertyName("entity_label")] string? EntityLabel,
    [property: JsonPropertyName("order_index")] int? OrderIndex,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("media_type")] string? MediaType,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("is_read")] bool IsRead);

public sealed record FollowedListFeedResponse(
    [property: JsonPropertyName("results")] IReadOnlyList<EntityReference> Results,
    [property: JsonPropertyName("page_info")] PageInfo PageInfo,
    [property: JsonPropertyName("bookmark_batch_limit")] int BookmarkBatchLimit,
    [property: JsonPropertyName("list_items")] IReadOnlyDictionary<string, FollowedListEntry> ListItems,
    [property: JsonPropertyName("rss_feed_items")] IReadOnlyDictionary<string, RssFeedItem> RssFeedItems,
    [property: JsonPropertyName("posts")] IReadOnlyDictionary<string, Post> Posts,
    [property: JsonPropertyName("bookmarks")] IReadOnlyDictionary<string, BookmarkPredicates>? Bookmarks,
    [property: JsonPropertyName("rss_feed_bookmarks")] IReadOnlyDictionary<string, BookmarkPredicates> RssFeedBookmarks,
    [property: JsonPropertyName("rss_feed_item_embeds")] IReadOnlyDictionary<string, UrlEmbed> RssFeedItemEmbeds,
    [property: JsonPropertyName("rss_feed_item_elections")] IReadOnlyDictionary<string, RssFeedItemElection> RssFeedItemElections,
    [property: JsonPropertyName("rss_feed_item_content_html")] IReadOnlyDictionary<string, string> RssFeedItemContentHtml,
    [property: JsonPropertyName("rss_feed_item_thumbnail_url")] IReadOnlyDictionary<string, string> RssFeedItemThumbnailUrl,
    [property: JsonPropertyName("rss_feed_item_hacker_news_references")] IReadOnlyDictionary<string, HackerNewsReferences> RssFeedItemHackerNewsReferences,
    [property: JsonPropertyName("related_posts_by_url_id")] IReadOnlyDictionary<string, IReadOnlyList<string>> RelatedPostsByUrlId,
    [property: JsonPropertyName("post_elections")] IReadOnlyDictionary<string, PostElection> PostElections,
    [property: JsonPropertyName("post_hacker_news_references")] IReadOnlyDictionary<string, HackerNewsReferences> PostHackerNewsReferences,
    [property: JsonPropertyName("posts_metrics")] IReadOnlyDictionary<string, PostMetrics> PostsMetrics,
    [property: JsonPropertyName("election_votes")] IReadOnlyDictionary<string, ElectionVote> ElectionVotes,
    [property: JsonPropertyName("communities")] IReadOnlyDictionary<string, Community> Communities);
