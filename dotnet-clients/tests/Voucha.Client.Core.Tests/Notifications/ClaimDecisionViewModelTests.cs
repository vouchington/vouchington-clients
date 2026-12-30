using System.Net;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Notifications;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Notifications;

public sealed class ClaimDecisionViewModelTests
{
  [Fact]
  public async Task OnlyMatchingClaimAppearsAfterTopicMergeAndRetryKeepsTheOpaqueCursor()
  {
    var response = ApiFixtureLoader.LoadResponse("native.topic-claims.page");
    var first = JsonNode.Parse(response)!;
    var claim = first["results"]![0]!;
    const string originalTopicId = "00000000-0000-7000-8000-000000000302";
    var destinationTopicId = claim["topic_id"]!.GetValue<string>();
    Assert.NotEqual(originalTopicId, destinationTopicId);
    var id = claim["id"]!.GetValue<string>();
    claim["id"] = "different";
    first["page_info"] = new JsonObject { ["end_cursor"] = "opaque+next", ["has_next_page"] = true };
    using var handler = new RecordingHandler([
        new(first.ToJsonString()), new("{}", HttpStatusCode.Forbidden), new(response)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new Session();
    var model = new ClaimDecisionViewModel(new VouchaApiClient(http), session, originalTopicId, id);
    var token = TestContext.Current.CancellationToken;
    await model.LoadAsync(token);
    Assert.Null(model.Claim);
    Assert.True(model.CanLoadMore);
    await model.LoadAsync(token);
    Assert.Equal(UiMessageKey.NativeDotnetModerationRebasedRestrictedTarget, model.Error);
    Assert.False(model.CanLoadMore);
    await model.LoadAsync(token);
    Assert.Equal(id, model.Claim?.Id);
    Assert.Equal(destinationTopicId, model.Claim?.TopicId);
    Assert.StartsWith($"/api/v1/topics/{originalTopicId}/claims?", handler.Requests[0].PathAndQuery);
    Assert.Null(model.Error);
    Assert.Equal(UiMessageKey.NativeTaxonomyModerationPending, model.DecisionTitleKey);
    Assert.All(handler.Requests, request => Assert.Contains("mine_only=true", request.PathAndQuery));
    Assert.Contains("after=opaque%2Bnext", handler.Requests[1].PathAndQuery);
    Assert.Equal(handler.Requests[1], handler.Requests[2]);

    session.Current = new(new User("other", "other"));
    await model.LoadAsync(token);
    Assert.Null(model.Claim);
    Assert.Equal(3, handler.Requests.Count);
  }

  [Theory]
  [InlineData("verified", "Your topic claim was verified")]
  [InlineData("rejected", "Your topic claim was rejected")]
  [InlineData("revoked", "Your topic claim was revoked")]
  public async Task AFailedRefreshReplacesThePreviousDecisionTitleAndRetryRestoresIt(string state, string title)
  {
    var page = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.topic-claims.page"))!;
    var claim = page["results"]![0]!;
    claim["state"] = state;
    var response = page.ToJsonString();
    using var handler = new RecordingHandler([
        new(response), new("{}", HttpStatusCode.Unauthorized), new("{}", HttpStatusCode.ServiceUnavailable), new(response)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new ClaimDecisionViewModel(new VouchaApiClient(http), new Session(),
        claim["topic_id"]!.GetValue<string>(), claim["id"]!.GetValue<string>());
    var token = TestContext.Current.CancellationToken;
    await model.LoadAsync(token);
    Assert.Equal(title, UiLocalization.English.Localize(model.DecisionTitleKey!.Value));
    await model.LoadAsync(token);
    Assert.Null(model.DecisionTitleKey);
    Assert.Equal(UiMessageKey.NativeDotnetCsharpSignedOut, model.Error);
    await model.LoadAsync(token);
    Assert.Null(model.DecisionTitleKey);
    Assert.Equal(UiMessageKey.NativeAuthoredPostUnavailable, model.Error);
    await model.LoadAsync(token);
    Assert.Null(model.Error);
    Assert.Equal(title, UiLocalization.English.Localize(model.DecisionTitleKey!.Value));
  }

  [Fact]
  public async Task StaffSecondFactorRefusalGivesSpecificRecoveryGuidance()
  {
    using var handler = new RecordingHandler("""{"code":"STAFF_MFA_REQUIRED"}""", HttpStatusCode.Forbidden);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new ClaimDecisionViewModel(new VouchaApiClient(http), new Session(), "topic", "claim");
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.Equal(UiMessageKey.SharedStaffMfaBannerTitle, model.Error);
    Assert.Null(model.DecisionTitleKey);
    model.Clear();
    Assert.Null(model.Error);
  }

  [Fact]
  public async Task ReadingAgainClearsAnyPreviousThrottleDeadline()
  {
    using var http = new HttpClient(new Throttled()) { BaseAddress = new Uri("https://api.test") };
    var model = new ClaimDecisionViewModel(new VouchaApiClient(http), new Session(), "topic", "claim", new Clock());
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.Equal(UiMessageKey.SharedRateLimitRetryLater, model.Error);
    Assert.Equal(DateTimeOffset.UnixEpoch.AddMinutes(2), model.RetryAt);
    Assert.Equal(DateTimeOffset.UnixEpoch.AddMinutes(2).ToLocalTime().ToString("G", UiLocalization.English.Culture),
        model.FormatRetryTime(UiLocalization.English));
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.Equal(UiMessageKey.SharedRateLimitRetryLater, model.Error);
    Assert.Null(model.RetryAt);
    Assert.Null(model.FormatRetryTime(UiLocalization.English));
    model.Clear();
    Assert.Null(model.Error);
  }

  private sealed class Clock : TimeProvider
  {
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch;
  }

  private sealed class Throttled : HttpMessageHandler
  {
    private bool first = true;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
      if (first) response.Headers.RetryAfter = new(TimeSpan.FromMinutes(2));
      first = false;
      return Task.FromResult(response);
    }
  }

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; set; } = new(new User("user-1", "claimant"));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
