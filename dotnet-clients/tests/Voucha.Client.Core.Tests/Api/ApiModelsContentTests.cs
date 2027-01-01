using System.Text.Json;
using Voucha.Client.Core.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed class ApiModelsContentTests
{
  [Fact]
  public void PostAppendsNewOptionalParametersForPositionalCompatibility()
  {
    var parameterNames = typeof(Post)
        .GetConstructors()
        .Single()
        .GetParameters()
        .Select(parameter => parameter.Name!)
        .ToArray();

    Assert.Equal(
        ["ApprovedAt", "InReviewAt", "RejectedAt", "PostExplicitCategories", "PostHashtags",
         "DeclaredLanguage", "LinguaRsDetectedLanguage", "Provenance", "StaffProvenance", "PlaceholderState"],
        parameterNames[^10..]);
  }

  [Fact]
  public void PostDecodesOptionalPublicContentProvenance()
  {
    const string withFacts = """
        {"id":"post-1","post_type":"discussion","title":"Title","markdown":"Body",
         "created_by_id":"user-1","provenance":{"via":"mcp","app":{"kind":"verified","client_id":"agent-1","client_name":"Example"}}}
        """;
    const string withoutFacts = """
        {"id":"post-2","post_type":"discussion","title":"Title","markdown":"Body",
         "created_by_id":"user-1"}
        """;
    const string plainFacts = """
        {"id":"post-3","post_type":"discussion","title":"Title","markdown":"Body",
         "created_by_id":"user-1","provenance":{"via":"api","app":null}}
        """;

    var labeled = JsonSerializer.Deserialize<Post>(withFacts);
    var unlabeled = JsonSerializer.Deserialize<Post>(withoutFacts);
    var plain = JsonSerializer.Deserialize<Post>(plainFacts);

    Assert.Equal("mcp", labeled?.Provenance?.Via);
    Assert.Equal("verified", labeled?.Provenance?.App?.Kind);
    Assert.Equal("agent-1", labeled?.Provenance?.App?.ClientId);
    Assert.Equal("Example", labeled?.Provenance?.App?.ClientName);
    Assert.Null(unlabeled?.Provenance);
    Assert.Equal("api", plain?.Provenance?.Via);
    Assert.Null(plain?.Provenance?.App);
  }

  [Fact]
  public void ContentApiModelsExposeOptionalDefaultsAndConstructedValues()
  {
    var now = DateTimeOffset.Parse("2026-06-28T10:00:00Z");
    var data = new RssFeedItemData("Episode 1", "Summary");
    var feed = new RssFeedItemFeed("feed-1", "Show", "podcast");
    var item = new RssFeedItem(
        "item-1", data, new ApiUrl(new Uri("https://example.com/item")), feed, "audio", now);

    Assert.Equal("Episode 1", data.Title);
    Assert.Equal("Summary", data.Description);
    Assert.Null(data.VideoPlatform);
    Assert.Equal(new Uri("https://example.com/item"), item.Url?.Url);
    Assert.Null(item.Url?.Id);
    Assert.Equal("feed-1", feed.Id);
    Assert.Equal("Show", feed.Title);
    Assert.Equal("podcast", feed.FeedType);
    Assert.Null(feed.Topic);
    Assert.Null(feed.PodcastShow);
    Assert.Equal("item-1", item.Id);
    Assert.Same(data, item.Data);
    Assert.Equal("audio", item.MediaType);
    Assert.Equal(now, item.PublishedAt);
    Assert.Null(item.Categories);
  }

  [Fact]
  public void PostDetailResponseExposesAllSidecars()
  {
    var post = new Post("post-1", "review", "Review", "Body", "user-1");
    var metrics = new PostMetrics(Count: new PostMetricCounts(1));
    var authorAside = new PostDetailAuthorAside("About", true, []);
    var electionVote = new ElectionVote("election_vote", "post-1", "user-1", ElectionVoteChoice.Like, DateTimeOffset.UnixEpoch);
    var postElection = new PostElection("post_election", "post-1", 2, 1, 0);
    var bookmarks = new Dictionary<string, IReadOnlyDictionary<string, bool>>(StringComparer.Ordinal)
    {
      ["post-1"] = new Dictionary<string, bool>(StringComparer.Ordinal) { ["save"] = true },
    };

    var response = new PostDetailResponse(
        authorAside,
        bookmarks,
        electionVote,
        "<p>Body</p>",
        post,
        postElection,
        metrics);

    Assert.Same(authorAside, response.AuthorAside);
    Assert.Same(bookmarks, response.Bookmarks);
    Assert.Same(electionVote, response.ElectionVote);
    Assert.Equal("<p>Body</p>", response.Html);
    Assert.Same(post, response.Post);
    Assert.Same(postElection, response.PostElection);
    Assert.Same(metrics, response.PostMetrics);
    Assert.Null(post.ApprovedAt);
    Assert.Null(post.InReviewAt);
    Assert.Null(post.RejectedAt);
  }

  [Fact]
  public void PostDeserializesExplicitTopicAndHashtagCategories()
  {
    var post = JsonSerializer.Deserialize<Post>("""
      {
        "id": "post-1",
        "post_type": "discussion",
        "title": "Fixture post",
        "markdown": "#Travel",
        "created_by_id": "user-1",
        "post_explicit_categories": [
          { "type": "topic", "topic_id": "topic-1", "topic_name": "Travel" },
          { "type": "hashtag", "hashtag": "#Travel" }
        ],
        "post_hashtags": [
          { "id": "hashtag-1", "key": "travel", "display_token": "#Travel", "topic_id": "topic-1" }
        ]
      }
      """)!;

    Assert.Collection(
        post.PostExplicitCategories!,
        topic =>
        {
          Assert.Equal("topic", topic.Type);
          Assert.Equal("topic-1", topic.TopicId);
          Assert.Equal("Travel", topic.TopicName);
          Assert.Null(topic.Hashtag);
        },
        hashtag =>
        {
          Assert.Equal("hashtag", hashtag.Type);
          Assert.Equal("#Travel", hashtag.Hashtag);
          Assert.Null(hashtag.TopicId);
        });
    var hashtag = Assert.Single(post.PostHashtags!);
    Assert.Equal(("hashtag-1", "travel", "#Travel", "topic-1"),
        (hashtag.Id, hashtag.Key, hashtag.DisplayToken, hashtag.TopicId));
  }

  [Fact]
  public void AuthoredContentTextDecodesOnlyWhenItsRequiredFieldsArePresent()
  {
    var content = JsonSerializer.Deserialize<AuthoredContentText>("""
      {"kind":"post","text":"Original content","declared_language":null,"lingua_rs_detected_language":"en"}
      """, VouchaApiJson.Options);

    Assert.Equal("post", content?.Kind);
    Assert.Equal("Original content", content?.Text);
    Assert.Equal("en", content?.LinguaRsDetectedLanguage);
    Assert.Null(JsonSerializer.Deserialize<AuthoredContentText?>("null", VouchaApiJson.Options));
  }

  [Theory]
  [InlineData("{}")]
  [InlineData("{\"kind\":\"post\"}")]
  [InlineData("{\"text\":\"Original content\"}")]
  [InlineData("{\"kind\":null,\"text\":\"Original content\"}")]
  [InlineData("{\"kind\":\"post\",\"text\":null}")]
  public void AuthoredContentTextRejectsMissingOrNullRequiredFields(string json)
  {
    Assert.ThrowsAny<ArgumentNullException>(() =>
        JsonSerializer.Deserialize<AuthoredContentText>(json, VouchaApiJson.Options));
  }
}
