using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record CombinedSearchResponse(
    [property: JsonPropertyName("topics")] IReadOnlyList<CombinedSearchTopic>? Topics,
    [property: JsonPropertyName("posts")] IReadOnlyList<CombinedSearchPost>? Posts,
    [property: JsonPropertyName("news")] IReadOnlyList<CombinedSearchNewsItem>? News,
    [property: JsonPropertyName("domains")] IReadOnlyList<CombinedSearchDomain>? Domains,
    [property: JsonPropertyName("communities")] IReadOnlyList<CombinedSearchCommunity>? Communities,
    [property: JsonPropertyName("people")] IReadOnlyList<CombinedSearchPerson>? People = null,
    [property: JsonPropertyName("sources")] IReadOnlyList<CombinedSearchSource>? Sources = null,
    [property: JsonPropertyName("lists")] IReadOnlyList<CombinedSearchList>? Lists = null,
    [property: JsonPropertyName("posts_page_info")] PageInfo? PostsPageInfo = null);

public enum CombinedSearchGroup { People, Sources, Lists }

public sealed record CombinedSearchPerson(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("username")] string Username);

public sealed record CombinedSearchSource(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("feed_type")] string FeedType,
    [property: JsonPropertyName("home_page_url")] RssFeedUrl? HomePageUrl,
    [property: JsonPropertyName("rss_feed_url")] RssFeedUrl RssFeedUrl,
    [property: JsonPropertyName("topic")] CombinedSearchTopic Topic);

public sealed record CombinedSearchList(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name);

public sealed record CombinedSearchTopic(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("slug")] string Slug,
    [property: JsonPropertyName("topic_type")] string TopicType);

public sealed record CombinedSearchPost(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("post_type")] string PostType,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("authored_title")] string? AuthoredTitle = null,
    [property: JsonPropertyName("declared_language")] string? DeclaredLanguage = null,
    [property: JsonPropertyName("lingua_rs_detected_language")] string? LinguaRsDetectedLanguage = null);

public sealed record CombinedSearchNewsItem(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("url")] Uri Url,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("feed_title")] string FeedTitle);

public sealed record CombinedSearchDomain(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("hostname")] string Hostname);

public sealed record CombinedSearchCommunity(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("slug")] string Slug,
    [property: JsonPropertyName("bookmarked")] bool Bookmarked);
