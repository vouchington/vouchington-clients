using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Topics;
using Xunit;

namespace Voucha.Client.Core.Tests.Topics;

public sealed class TopicHierarchyTests
{
  private static string Fixture(string suffix = "") => ApiFixtureLoader.LoadResponse("native.topics.hierarchy" + suffix);

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task FailedSideKeepsRowsAndCursorWhileOtherSideContinues(bool firstParents)
  {
    var token = TestContext.Current.CancellationToken;
    using var handler = new RecordingHandler([
        new RecordedResponse(Fixture()),
        new RecordedResponse("{}", HttpStatusCode.ServiceUnavailable),
        new RecordedResponse(Fixture(firstParents ? ".children" : ".parents")),
        new RecordedResponse(Fixture(firstParents ? ".parents" : ".children")),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new TopicDetailViewModel(new ApiTopicsService(new VouchaApiClient(http)));
    await model.LoadAsync("test-topic", token);
    var first = firstParents ? model.Parents : model.Children;
    var second = firstParents ? model.Children : model.Parents;
    await first.ContinueAsync(token);
    Assert.True(first.HasError);
    Assert.Single(first.Links);
    await second.ContinueAsync(token);
    Assert.True(first.HasError);
    Assert.Equal(2, second.Links.Count);
    await first.ContinueAsync(token);
    Assert.False(first.HasError);
    Assert.False(first.HasMore);
    Assert.False(second.HasMore);
    Assert.Equal(["Finance", "Money"], model.Parents.Links.Select(row => row.Name.VerbatimValue));
    Assert.Equal(["Travel", "Miles"], model.Children.Links.Select(row => row.Name.VerbatimValue));
    Assert.Equal("Parent topics (2+)", model.Parents.Heading);
    Assert.Equal("Subtopics (2+)", model.Children.Heading);
    Assert.Equal(handler.Requests[1].PathAndQuery, handler.Requests[3].PathAndQuery);
    var parents = firstParents ? 1 : 2;
    Assert.Equal("/api/v1/topics/test-topic?parents_after=parent%2B%2F%3D", handler.Requests[parents].PathAndQuery);
    Assert.Equal("/api/v1/topics/test-topic?children_after=child%2B%2F%3D", handler.Requests[3 - parents].PathAndQuery);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task LateResponseCannotChangeAnotherTopicOrDisappearedPage(bool navigate)
  {
    var token = TestContext.Current.CancellationToken;
    using var handler = new DelayedPage();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new TopicDetailViewModel(new ApiTopicsService(new VouchaApiClient(http)));
    await model.LoadAsync("test-topic", token);
    var pending = model.Parents.ContinueAsync(token);
    await handler.Started.Task.WaitAsync(token);
    await model.Parents.ContinueAsync(token);
    await model.Children.ContinueAsync(token);
    Assert.Equal(2, model.Children.Links.Count);
    if (navigate) await model.LoadAsync("other", token);
    else model.Deactivate();
    handler.Release.SetResult();
    await pending;
    Assert.Equal(navigate ? 1 : 0, model.Parents.Links.Count);
    Assert.Equal(navigate ? 1 : 0, model.Children.Links.Count);
    Assert.False(model.Parents.IsLoading);
    Assert.False(model.Parents.HasError);
  }

  private sealed class DelayedPage : HttpMessageHandler
  {
    internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var uri = request.RequestUri!;
      var body = Fixture();
      if (uri.Query.Contains("parents_after", StringComparison.Ordinal))
      {
        Started.SetResult();
        await Release.Task.WaitAsync(cancellationToken);
        body = Fixture(".parents");
      }
      else if (uri.Query.Contains("children_after", StringComparison.Ordinal)) body = Fixture(".children");
      else if (uri.AbsolutePath.EndsWith("/other", StringComparison.Ordinal))
        body = body.Replace("topic-1", "topic-other", StringComparison.Ordinal);
      return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
    }
  }
}
