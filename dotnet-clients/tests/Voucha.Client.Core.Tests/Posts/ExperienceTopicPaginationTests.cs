using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Pagination;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed class ExperienceTopicPaginationTests
{
  [Fact]
  public async Task FollowsIncompatibleAndEmptyPagesThenAppendsUniqueMatchesAfterRetry()
  {
    var token = TestContext.Current.CancellationToken;
    using var handler = new RecordingHandler([
        Page("a+/=", "bank", "bank_account"), Page("second"), Page("third", "first"),
        new RecordedResponse("{}", HttpStatusCode.ServiceUnavailable),
        Page("fourth", "first"), Page(null, "last"),
    ]);
    using var http = Client(handler);
    using var model = Composer(http);
    await model.SearchExperienceTopicsAsync(" card ", token);
    Assert.Equal("first", Assert.Single(model.TopicMatches).Id);
    Assert.True(model.CanLoadMoreTopics);
    Assert.False(model.NoMatchingTopics);
    Assert.Equal("/api/v1/topics?after=a%2B%2F%3D&q=card", handler.Requests[1].PathAndQuery);
    await model.LoadMoreExperienceTopicsAsync(token);
    Assert.True(model.TopicSearchFailed);
    Assert.Equal("first", Assert.Single(model.TopicMatches).Id);
    await model.LoadMoreExperienceTopicsAsync(token);
    Assert.False(model.TopicSearchFailed);
    Assert.Equal(["first", "last"], model.TopicMatches.Select(topic => topic.Id));
    Assert.False(model.CanLoadMoreTopics);
    await model.LoadMoreExperienceTopicsAsync(token);
    Assert.Equal(6, handler.Requests.Count);
    Assert.Equal("/api/v1/topics?after=third&q=card", handler.Requests[3].PathAndQuery);
    Assert.Equal(handler.Requests[3].PathAndQuery, handler.Requests[4].PathAndQuery);
    Assert.Equal("/api/v1/topics?after=fourth&q=card", handler.PathAndQuery);
  }

  [Fact]
  public async Task BoundedEmptyContinuationDoesNotReportNoMatchesUntilExhaustion()
  {
    var token = TestContext.Current.CancellationToken;
    using var handler = new RecordingHandler(Enumerable.Range(1, EmptyPageContinuation.MaxConsecutiveEmptyPages)
        .Select(n => Page($"next-{n}")).Append(Page(null)));
    using var http = Client(handler);
    using var model = Composer(http);
    await model.SearchExperienceTopicsAsync("card", token);
    Assert.Equal(EmptyPageContinuation.MaxConsecutiveEmptyPages, handler.Requests.Count);
    Assert.False(model.NoMatchingTopics);
    Assert.True(model.CanLoadMoreTopics);
    await model.LoadMoreExperienceTopicsAsync(token);
    Assert.True(model.NoMatchingTopics);
    Assert.False(model.CanLoadMoreTopics);
    await model.SearchExperienceTopicsAsync(" ", token);
    Assert.False(model.NoMatchingTopics);
    Assert.False(model.CanLoadMoreTopics);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task InFlightPageCannotReplaceANewerQueryOrTemplate(bool newQuery)
  {
    var token = TestContext.Current.CancellationToken;
    using var handler = new RecordingHandler([Page("old", "original"), Page("stale", "late"), Page(null, "new")]);
    using var gate = new HoldSecondResponse(handler);
    using var http = Client(gate);
    using var model = Composer(http);
    await model.SearchExperienceTopicsAsync("card", token);
    var inFlight = model.LoadMoreExperienceTopicsAsync(token);
    await gate.Started.Task.WaitAsync(token);
    Assert.False(model.CanLoadMoreTopics);
    await model.LoadMoreExperienceTopicsAsync(token);
    Assert.Equal(2, handler.Requests.Count);
    if (newQuery) await model.SearchExperienceTopicsAsync("replacement", token);
    else model.ExperienceTemplateKey = "bank_account";
    gate.Release.SetResult();
    await inFlight;
    Assert.False(model.CanLoadMoreTopics);
    Assert.False(model.TopicSearchFailed);
    if (newQuery)
    {
      Assert.Equal("/api/v1/topics?q=replacement", handler.PathAndQuery);
      Assert.Equal("new", Assert.Single(model.TopicMatches).Id);
    }
    else Assert.Empty(model.TopicMatches);
  }

  private static HttpClient Client(HttpMessageHandler handler) => new(handler) { BaseAddress = new Uri("https://api.test") };

  private static PostComposeViewModel Composer(HttpClient http)
  {
    var client = new VouchaApiClient(http);
    return new PostComposeViewModel(new ApiPostsService(client), new AppConfig(http.BaseAddress!, "site-key", true),
        sessionStore: new ConfirmationSessionStore(), experienceClient: client)
    {
      PostType = PostComposeTypes.Experience,
      ExperienceTemplateKey = "credit_card",
    };
  }

  private static RecordedResponse Page(string? cursor, string? id = null, string template = "credit_card")
  {
    var topics = new Dictionary<string, Topic>();
    if (id is not null) topics[id] = new Topic(id, id, id, "card", ExperienceTemplateKey: template);
    return new RecordedResponse(JsonSerializer.Serialize(new
    {
      topics,
      results = topics.Keys.Select(key => new { id = key }),
      page_info = new { end_cursor = cursor, has_next_page = cursor is not null },
    }, VouchaApiJson.Options));
  }

  private sealed class HoldSecondResponse(HttpMessageHandler inner) : DelegatingHandler(inner)
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var response = await base.SendAsync(request, cancellationToken);
      if (request.RequestUri!.Query.Contains("after=old", StringComparison.Ordinal))
      {
        Started.SetResult();
        await Release.Task.WaitAsync(cancellationToken);
      }
      return response;
    }
  }
}
