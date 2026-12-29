using System.Net;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Topics;
using Xunit;

namespace Voucha.Client.Core.Tests.Topics;

public sealed class PendingTopicClaimsTests
{
  [Fact]
  public async Task FailedContinuationKeepsClaimsAndCursorUntilTheAdministratorChanges()
  {
    var first = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.pending"))!;
    first["page_info"] = new JsonObject { ["end_cursor"] = "a+b/c=", ["has_next_page"] = true };
    var next = first.DeepClone();
    next["page_info"] = null;
    var extra = first["claims"]![0]!.DeepClone();
    extra["id"] = "second";
    next["claims"]!.AsArray().Add(extra);
    using var handler = new RecordingHandler([
        new(first.ToJsonString()), new("{}", HttpStatusCode.BadGateway), new(next.ToJsonString())]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new Session();
    var model = new PendingTopicClaimsViewModel(new VouchaApiClient(http), session);
    var token = TestContext.Current.CancellationToken;
    await model.LoadMoreAsync(token);
    Assert.Equal("Example topic", Assert.Single(model.Claims).TopicName);
    Assert.True(model.HasMore);
    await model.LoadMoreAsync(token);
    Assert.True(model.HasError);
    Assert.Single(model.Claims);
    await model.LoadMoreAsync(token);
    Assert.Equal(2, model.Claims.Count);
    Assert.Equal("second", model.Claims.Last().Id);
    Assert.False(model.HasMore);
    Assert.False(model.HasError);
    Assert.Equal("/api/v1/admin/topic-claims?after=a%2Bb%2Fc%3D", handler.Requests[1].PathAndQuery);
    Assert.Equal(handler.Requests[1], handler.Requests[2]);
    session.Current = new(new User("viewer", "member"));
    await model.LoadMoreAsync(token);
    Assert.Empty(model.Claims);
    Assert.Equal(3, handler.Requests.Count);
  }

  [Fact]
  public async Task PendingAndVerifiedQueuesKeepSeparateCursorsAndRetryTheFailedPage()
  {
    var token = TestContext.Current.CancellationToken;
    var pending = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.pending"))!;
    pending["page_info"] = new JsonObject { ["end_cursor"] = "p+", ["has_next_page"] = true };
    var verified = pending.DeepClone();
    verified["page_info"]!["end_cursor"] = "v/";
    verified["claims"]![0] = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.verification"))!
        ["claim"]!.DeepClone();
    verified["claims"]![0]!["id"] = "verified";
    var next = verified.DeepClone();
    next["page_info"] = null;
    next["claims"]![0]!["id"] = "second";
    using var handler = new RecordingHandler([
        new(pending.ToJsonString()), new(verified.ToJsonString()), new("{}", HttpStatusCode.BadGateway),
        new("""{"claims":[]}"""), new(next.ToJsonString())]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new PendingTopicClaimsViewModel(new VouchaApiClient(http), new Session());
    await model.LoadMoreAsync(token);
    var first = Assert.Single(model.Claims);
    await model.SwitchQueueAsync(token);
    Assert.Equal("verified", Assert.Single(model.Claims).Id);
    await model.LoadMoreAsync(token);
    Assert.True(model.HasError);
    Assert.Contains("after=v%2F", handler.PathAndQuery);
    Assert.Contains("verified_only=true", handler.PathAndQuery);
    await model.SwitchQueueAsync(token);
    Assert.Same(first, Assert.Single(model.Claims));
    Assert.False(model.HasError);
    await model.LoadMoreAsync(token);
    Assert.Equal("/api/v1/admin/topic-claims?after=p%2B", handler.PathAndQuery);
    await model.SwitchQueueAsync(token);
    Assert.True(model.HasError);
    await model.LoadMoreAsync(token);
    Assert.Equal(handler.Requests[2], handler.Requests[4]);
    Assert.Equal(["verified", "second"], model.Claims.Select(claim => claim.Id));
    Assert.False(model.HasMore);
  }

  [Fact]
  public async Task FailedOrMismatchedDecisionKeepsEvidenceAndAStaleSessionCannotRetry()
  {
    var token = TestContext.Current.CancellationToken;
    var session = new Session();
    using var handler = new RecordingHandler([
        new(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.pending")),
        new("{}", HttpStatusCode.BadGateway),
        new(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.rejection"))]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new PendingTopicClaimsViewModel(new VouchaApiClient(http), session);
    await model.LoadMoreAsync(token);
    var claim = Assert.Single(model.Claims);
    await model.DecideAsync(claim, TopicClaimDecision.Reject, " ", token);
    await model.DecideAsync(claim, TopicClaimDecision.Revoke, "wrong queue", token);
    Assert.Single(handler.Requests);
    await model.DecideAsync(claim, TopicClaimDecision.Verify, null, token);
    Assert.True(model.DecisionFailed);
    Assert.Same(claim, Assert.Single(model.Claims));
    await model.DecideAsync(claim, TopicClaimDecision.Verify, null, token);
    Assert.True(model.DecisionFailed);
    Assert.Same(claim, Assert.Single(model.Claims));
    session.Current = session.Current with { NativeSessionEpoch = 1 };
    await model.DecideAsync(claim, TopicClaimDecision.Verify, null, token);
    Assert.Empty(model.Claims);
    Assert.False(model.IsAuthorized);
    Assert.Equal(3, handler.Requests.Count);
  }

  [Fact]
  public async Task ADecisionStaysBoundToOneSessionAndCannotRepopulateTheClosedPage()
  {
    var token = TestContext.Current.CancellationToken;
    var session = new Session();
    session.Current = session.Current with { NativeSessionEpoch = 7 };
    using var handler = new HeldVerification();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new PendingTopicClaimsViewModel(new VouchaApiClient(http), session);
    await model.LoadMoreAsync(token);
    var claim = Assert.Single(model.Claims);
    var send = model.DecideAsync(claim, TopicClaimDecision.Verify, null, token);
    await handler.Started.Task.WaitAsync(token);
    try
    {
      await model.DecideAsync(claim, TopicClaimDecision.Verify, null, token);
      await model.SwitchQueueAsync(token);
      Assert.True(model.IsLoading);
      Assert.False(model.ShowingVerified);
      Assert.Equal(1, handler.Verifications);
      model.Clear();
    }
    finally
    {
      handler.Release.TrySetResult();
      await send;
    }
    Assert.Empty(model.Claims);
    Assert.False(model.DecisionFailed);
    Assert.False(model.IsLoading);
    await model.LoadMoreAsync(token);
    Assert.Single(model.Claims);
  }

  [Theory]
  [InlineData(false, HttpStatusCode.Unauthorized, "{}", "Signed out.")]
  [InlineData(false, HttpStatusCode.Forbidden, "{}", "Restricted target")]
  [InlineData(false, HttpStatusCode.Forbidden, """{"code":"STAFF_MFA_REQUIRED"}""", "Sign in with two-factor to use your staff tools")]
  [InlineData(true, HttpStatusCode.Unauthorized, "{}", "Signed out.")]
  [InlineData(true, HttpStatusCode.Forbidden, "{}", "Restricted target")]
  [InlineData(true, HttpStatusCode.Forbidden, """{"code":"STAFF_MFA_REQUIRED"}""", "Sign in with two-factor to use your staff tools")]
  public async Task AccessFailureClearsBothQueuesAndStartsFreshOnRetry(
      bool revoke, HttpStatusCode status, string body, string message)
  {
    var token = TestContext.Current.CancellationToken;
    var pending = ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.pending");
    var verified = JsonNode.Parse(pending)!;
    verified["claims"]![0] = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.verification"))!
        ["claim"]!.DeepClone();
    verified["page_info"] = new JsonObject { ["end_cursor"] = "stale", ["has_next_page"] = true };
    using var handler = new RecordingHandler([
        new(pending), new(verified.ToJsonString()), new(body, status), new("""{"claims":[]}"""), new("""{"claims":[]}""")]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new PendingTopicClaimsViewModel(new VouchaApiClient(http), new Session());
    await model.LoadMoreAsync(token);
    Assert.Single(model.Claims);
    await model.SwitchQueueAsync(token);
    var claim = Assert.Single(model.Claims);
    if (revoke) await model.DecideAsync(claim, TopicClaimDecision.Revoke, "Withdrawn", token);
    else await model.LoadMoreAsync(token);
    Assert.False(model.DecisionFailed);
    Assert.True(model.ShowingVerified);
    Assert.Empty(model.Claims);
    Assert.Equal(message, UiLocalization.English.Localize(model.LoadError!.Value));
    await model.LoadMoreAsync(token);
    Assert.Null(model.LoadError);
    Assert.Equal("/api/v1/admin/topic-claims?verified_only=true", handler.PathAndQuery);
    await model.SwitchQueueAsync(token);
    Assert.Empty(model.Claims);
    Assert.Equal("/api/v1/admin/topic-claims", handler.PathAndQuery);
    Assert.Equal(5, handler.Requests.Count);
  }

  [Fact]
  public async Task InterruptedListAndDecisionBodiesLeaveTheQueueUsableWithoutRepeatingTheDecision()
  {
    using var handler = new InterruptedResponses();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new PendingTopicClaimsViewModel(new VouchaApiClient(http), new Session());
    var token = TestContext.Current.CancellationToken;
    await model.LoadMoreAsync(token);
    Assert.False(model.IsLoading);
    Assert.True(model.HasMore);
    Assert.Equal(UiMessageKey.NativeSwiftModerationReportsReviewQueueLoadFailed, model.LoadError);
    await model.LoadMoreAsync(token);
    Assert.Null(model.LoadError);
    var claim = Assert.Single(model.Claims);
    await model.DecideAsync(claim, TopicClaimDecision.Verify, null, token);
    Assert.False(model.IsLoading);
    Assert.True(model.DecisionFailed);
    Assert.Same(claim, Assert.Single(model.Claims));
    Assert.Equal(1, handler.Posts);
    Assert.Equal(2, handler.DroppedBodies);
  }

  private sealed class InterruptedResponses : HttpMessageHandler
  {
    private bool first = true;
    internal int DroppedBodies { get; private set; }
    internal int Posts { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Post) Posts++;
      HttpContent content = first || request.Method == HttpMethod.Post
          ? new StreamContent(new InterruptedStream(() => DroppedBodies++))
          : new StringContent(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.pending"));
      first = false;
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }
  }

  private sealed class InterruptedStream(Action dropped) : MemoryStream([1])
  {
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
      dropped();
      return ValueTask.FromException<int>(new HttpIOException(HttpRequestError.ResponseEnded));
    }
  }

  private sealed class HeldVerification : HttpMessageHandler
  {
    internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal int Verifications { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var post = request.Method == HttpMethod.Post;
      if (post)
      {
        Verifications++;
        Started.TrySetResult();
        if (Verifications == 1) await Release.Task.WaitAsync(cancellationToken);
      }
      Assert.True(request.Options.TryGetValue(ClientMetadataHandler.ExpectedSessionEpoch, out var epoch));
      Assert.Equal(7, epoch);
      var fixture = post ? "native.moderation.topic-claims.verification" : "native.moderation.topic-claims.pending";
      return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(ApiFixtureLoader.LoadResponse(fixture)) };
    }
  }

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; set; } = new(new User("viewer", "staff", Roles: ["administrator"]));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
