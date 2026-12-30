using System.Net;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Topics;
using Xunit;

namespace Voucha.Client.Core.Tests.Topics;

public sealed class TopicRelationPreviewTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;
  private static string Topic => ApiFixtureLoader.LoadResponse("web.topics.show.default")
      .Replace("topic-1", "topic-3", StringComparison.Ordinal);

  [Fact]
  public async Task ResolveRepeatedIdsWithinTheirSectionAndClearOnDeactivate()
  {
    var handler = new RecordingHandler([new(Topic), new(ApiFixtureLoader.LoadResponse("native.topics.relation-previews"))]);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var api = new VouchaApiClient(http);
    using var model = new TopicDetailViewModel(new ApiTopicsService(api), apiClient: api);
    await model.LoadAsync("alias", Token);
    await model.LoadRelationPreviewsAsync(Token);

    Assert.Equal(HttpMethod.Get, handler.Method);
    Assert.Equal("/api/v1/topics/topic-3/relation-previews", handler.PathAndQuery);
    Assert.Equal(2, model.RelationPreviews.Count);
    Assert.Contains(model.RelationPreviews, section =>
        section.Heading.Key == UiMessageKey.NativeDotnetTagManagementCategories && Assert.Single(section.Links) == new TopicPreviewLink(UiText.UserContent("Finance"), "/topic/topic-1"));
    Assert.Contains(model.RelationPreviews, section =>
        section.Heading.Key == UiMessageKey.NativeDotnetTagManagementRelatedTopics && Assert.Single(section.Links) == new TopicPreviewLink(UiText.UserContent("Budgeting"), "/topic/topic-2"));
    model.Deactivate();
    Assert.Empty(model.RelationPreviews);
  }

  [Fact]
  public async Task FailedAsidePreservesLoadedTopicAndCanBeRequestedAgain()
  {
    var handler = new RecordingHandler([new(Topic), new("{}", HttpStatusCode.NotFound),
        new(ApiFixtureLoader.LoadResponse("native.topics.relation-previews"))]);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var api = new VouchaApiClient(http);
    using var model = new TopicDetailViewModel(new ApiTopicsService(api), apiClient: api);
    await model.LoadAsync("alias", Token);
    await model.LoadRelationPreviewsAsync(Token);
    Assert.Equal(LoadState.Loaded, model.State);
    Assert.Equal("topic-3", model.Topic?.Id);
    Assert.Null(model.ErrorMessage);
    Assert.Empty(model.RelationPreviews);
    await model.LoadRelationPreviewsAsync(Token);
    Assert.Equal(2, model.RelationPreviews.Count);
  }

  [Theory]
  [InlineData("fediverse_instance", "/instance/topic-2")]
  [InlineData("rss_feed", "/source/topic-2")]
  [InlineData("topic_recommendation", "/topic-recommendations/topic-2")]
  [InlineData("other/path", null)]
  public async Task RelatedTopicUsesItsOwnRouteType(string type, string? expected)
  {
    var body = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.topics.relation-previews"))!;
    body["related"]!["entity_relations"]!.AsObject().Single().Value!["object_data"]!["topic_type"] = type;
    var handler = new RecordingHandler([new(Topic), new(body.ToJsonString())]);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var api = new VouchaApiClient(http);
    using var model = new TopicDetailViewModel(new ApiTopicsService(api), apiClient: api);
    await model.LoadAsync("alias", Token);
    await model.LoadRelationPreviewsAsync(Token);
    var related = model.RelationPreviews.SingleOrDefault(section =>
        section.Heading.Key == UiMessageKey.NativeDotnetTagManagementRelatedTopics);
    Assert.Equal(expected, related?.Links.Single().TargetPath);
  }

  [Fact]
  public async Task OnlyWellFormedSupportedTargetsArePresented()
  {
    var body = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.topics.relation-previews"))!;
    JsonNode Section(string key)
    {
      var section = JsonNode.Parse(ApiFixtureLoader.LoadResponse($"native.entity-relations.post.related.{key}.default"))!;
      var relation = section["entity_relations"]!.AsObject().Single().Value!;
      relation["subject_id"] = "topic-3";
      return section;
    }
    body["faq"] = Section("post");
    body["terms_of_service"] = Section("url");
    body["landing_page"] = Section("url");
    body["terms_of_service"]!["entity_relations"]!.AsObject().Single().Value!["object_data"]!["url"] = "javascript:alert(0)";
    body["landing_page"]!["entity_relations"]!.AsObject().Single().Value!["object_data"]!["url"] = "https://example.org";
    body["category"]!["entity_relations"]!.AsObject().Single().Value!["object_data"]!["id"] = "other-id";
    body["related"]!["entity_relations"]!.AsObject().Single().Value!["subject_id"] = "other-topic";
    var handler = new RecordingHandler([new(Topic), new(body.ToJsonString())]);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var api = new VouchaApiClient(http);
    using var model = new TopicDetailViewModel(new ApiTopicsService(api), apiClient: api);
    await model.LoadAsync("alias", Token);
    await model.LoadRelationPreviewsAsync(Token);
    var links = model.RelationPreviews.SelectMany(section => section.Links).ToArray();
    Assert.Equal(2, links.Length);
    Assert.Contains(new TopicPreviewLink(UiText.UserContent("Related Post"), "/discussion/post-2"), links);
    Assert.Contains(new TopicPreviewLink(UiText.ProtocolValue("https://example.org"), ExternalUri: new("https://example.org")), links);
  }
}
