using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.NativeBilling;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.NativeBilling;

public sealed partial class ApiMembershipPurchaseTransportTests
{
  private const string Intent = "native.memberships.purchase-intent.apple.default";
  private const string Submission = "native.memberships.verification.pending.default";
  private const long Epoch = 71;

  [Theory]
  [InlineData(Intent)]
  [InlineData("native.memberships.purchase-intent.apple.macos")]
  [InlineData("native.memberships.purchase-intent.microsoft.default")]
  [InlineData("native.memberships.purchase-intent.google.default")]
  [InlineData("native.memberships.purchase-intent.conflict.default")]
  public async Task IntentPreservesTheStoreLaunchOrReturnsEligibilityConflict(string fixture)
  {
    using var handler = Response(fixture);
    using var http = Http(handler);
    var result = await Transport(http).CreateIntentAsync(
        Request<NativeMembershipIntentBody>(fixture), TestContext.Current.CancellationToken);
    AssertRequest(handler, fixture);
    if (Fixture(fixture).Status == 409)
    {
      Assert.Equal(MembershipIntentKind.Conflict, result.Kind);
      Assert.Null(result.Created);
      Assert.Equal(MembershipFixture.Decode<NativeMembershipPurchaseConflict>(fixture), result.Conflict);
      return;
    }
    Assert.Equal(MembershipIntentKind.Created, result.Kind);
    Assert.Null(result.Conflict);
    var expected = MembershipFixture.Decode<NativeMembershipPurchaseIntentResponse>(fixture).PurchaseIntent;
    Assert.Equal(expected.Id, result.Created!.PurchaseIntent.Id);
    Assert.True(JsonElement.DeepEquals(expected.Launch, result.Created.PurchaseIntent.Launch));
  }

  [Theory]
  [InlineData("native.memberships.verification.pending.google", HttpStatusCode.Accepted, MembershipVerificationKind.Created)]
  [InlineData("native.memberships.verification.pending.microsoft", HttpStatusCode.Accepted, MembershipVerificationKind.Created)]
  [InlineData(Submission, HttpStatusCode.Accepted, MembershipVerificationKind.Created)]
  [InlineData(Submission, HttpStatusCode.OK, MembershipVerificationKind.Replayed)]
  public async Task VerificationPreservesEvidenceAndClassifiesReplayByStatus(
      string fixture, HttpStatusCode status, MembershipVerificationKind kind)
  {
    using var handler = new RecordingHandler(MembershipFixture.Json(fixture), status);
    using var http = Http(handler);
    var result = await Transport(http).SubmitVerificationAsync(
        Request<NativeMembershipVerificationSubmission>(fixture), TestContext.Current.CancellationToken);
    AssertRequest(handler, fixture);
    Assert.Equal(kind, result.Kind);
    Assert.Equal(MembershipFixture.Decode<NativeMembershipVerificationResponse>(fixture), result.Verification);
  }

  [Theory]
  [InlineData("pending")]
  [InlineData("verified")]
  [InlineData("rejected")]
  [InlineData("conflict")]
  public async Task PollReadsOnlyTheRequestedVerification(string status)
  {
    var fixture = $"native.memberships.verification-status.{status}.default";
    var expected = MembershipFixture.Decode<NativeMembershipVerificationResponse>(fixture);
    using var handler = Response(fixture);
    using var http = Http(handler);
    var result = await Transport(http).VerificationAsync(expected.Verification.Id, TestContext.Current.CancellationToken);
    AssertRequest(handler, fixture);
    Assert.Equal(expected, result);
  }

  [Fact]
  public async Task MembershipRefreshReadsTheAuthoritativeLifecycle()
  {
    const string fixture = "native.memberships.me.lifecycle.default";
    using var handler = Response(fixture);
    using var http = Http(handler);
    var result = await Transport(http).MembershipAsync(TestContext.Current.CancellationToken);
    AssertRequest(handler, fixture);
    Assert.Equal("apple_subscriptions", result.Management!.Destination);
    var expected = MembershipFixture.Decode<NativeMembershipOverview>(fixture);
    Assert.Equal(expected.Pending.Verifications, result.Pending.Verifications);
  }

  [Theory]
  [InlineData(HttpStatusCode.Created)]
  [InlineData(HttpStatusCode.Conflict)]
  [InlineData(HttpStatusCode.ServiceUnavailable)]
  public async Task UnacknowledgedVerificationDoesNotExposeTheResponseOrRetry(HttpStatusCode status)
  {
    using var handler = new RecordingHandler("""{"error":"synthetic-sensitive-value"}""", status);
    using var http = Http(handler);
    var error = await Assert.ThrowsAsync<VouchaApiException>(() => Transport(http).SubmitVerificationAsync(
        Request<NativeMembershipVerificationSubmission>(Submission), TestContext.Current.CancellationToken));
    Assert.Equal(status, error.StatusCode);
    Assert.Null(error.ResponseBody);
    Assert.DoesNotContain("synthetic-sensitive-value", error.ToString(), StringComparison.Ordinal);
    Assert.Single(handler.Requests);
  }

  [Theory]
  [InlineData("{}")]
  [InlineData("""{"verification":null}""")]
  [InlineData("""{"verification":{"synthetic-sensitive-value":""")]
  public async Task InvalidAcceptedResponseIsNotAnAcknowledgement(string json)
  {
    using var handler = new RecordingHandler(json, HttpStatusCode.Accepted);
    using var http = Http(handler);
    var error = await Assert.ThrowsAsync<VouchaApiDecodeException>(() => Transport(http).SubmitVerificationAsync(
        Request<NativeMembershipVerificationSubmission>(Submission), TestContext.Current.CancellationToken));
    Assert.DoesNotContain("synthetic-sensitive-value", error.ToString(), StringComparison.Ordinal);
    Assert.Null(error.InnerException);
  }

  [Fact]
  public async Task RejectsAResultForAnotherTransactionOrProvider()
  {
    using var handler = new RecordingHandler(MembershipFixture.Json(Submission));
    using var http = Http(handler);
    var transport = Transport(http);
    var token = TestContext.Current.CancellationToken;
    await Assert.ThrowsAsync<VouchaApiDecodeException>(() => transport.VerificationAsync("different", token));
    var submission = Request<NativeMembershipVerificationSubmission>(Submission) with { Provider = "google_play" };
    await Assert.ThrowsAsync<VouchaApiDecodeException>(() => transport.SubmitVerificationAsync(submission, token));
  }

  [Fact]
  public async Task UnknownConflictCannotBecomeEligibilityOrLaunch()
  {
    using var handler = new RecordingHandler("""{"code":"OTHER_CONFLICT"}""", HttpStatusCode.Conflict);
    using var http = Http(handler);
    await Assert.ThrowsAsync<VouchaApiDecodeException>(() => Transport(http).CreateIntentAsync(
        Request<NativeMembershipIntentBody>(Intent), TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task UnexpectedSuccessStatusCannotOpenAnIntentOrConfirmAPoll()
  {
    using var handler = new RecordingHandler(
    [
      new RecordedResponse(MembershipFixture.Json(Intent), HttpStatusCode.OK),
      new RecordedResponse(MembershipFixture.Json(Submission), HttpStatusCode.Accepted),
      new RecordedResponse(MembershipFixture.Json("native.memberships.me.default"), HttpStatusCode.Created),
    ]);
    using var http = Http(handler);
    var transport = Transport(http);
    var token = TestContext.Current.CancellationToken;
    var id = MembershipFixture.Decode<NativeMembershipVerificationResponse>(Submission).Verification.Id;
    await Assert.ThrowsAsync<VouchaApiException>(() => transport.CreateIntentAsync(Request<NativeMembershipIntentBody>(Intent), token));
    await Assert.ThrowsAsync<VouchaApiException>(() => transport.VerificationAsync(id, token));
    await Assert.ThrowsAsync<VouchaApiException>(() => transport.MembershipAsync(token));
  }

  [Fact]
  public async Task AbsoluteRetryAfterPreventsAnImmediateServerErrorReplay()
  {
    using var handler = new RetryLaterHandler();
    using var http = new HttpClient(new EpochHandler(handler)) { BaseAddress = new Uri("https://example.test") };
    var error = await Assert.ThrowsAsync<VouchaApiException>(() => Transport(http).CreateIntentAsync(
        Request<NativeMembershipIntentBody>(Intent), TestContext.Current.CancellationToken));
    Assert.True(error.RetryAfter > TimeSpan.Zero);
    Assert.False(MembershipTransportFailure.CanRetryImmediately(error));
  }

  private sealed class RetryLaterHandler : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
      response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(DateTimeOffset.UtcNow.AddHours(1));
      return Task.FromResult(response);
    }
  }

  [Fact]
  public async Task StripeIsNeverPosted()
  {
    using var handler = Response(Intent);
    using var http = Http(handler);
    var transport = Transport(http);
    var token = TestContext.Current.CancellationToken;
    await Assert.ThrowsAsync<ArgumentException>(() => transport.CreateIntentAsync(
        Request<NativeMembershipIntentBody>(Intent) with { Provider = "stripe" }, token));
    await Assert.ThrowsAsync<ArgumentException>(() => transport.SubmitVerificationAsync(
        Request<NativeMembershipVerificationSubmission>(Submission) with { Provider = "stripe" }, token));
    Assert.Empty(handler.Requests);
  }

  private static ApiFixtureLoader.ApiFixtureManifestEntry Fixture(string name) =>
      ApiFixtureLoader.ManifestFixtures.Single(entry => entry.Id == name);

  private static T Request<T>(string name) =>
      Fixture(name).RequestBody!.Value.Deserialize<T>(VouchaApiJson.Options)!;

  private static RecordingHandler Response(string name) =>
      new(MembershipFixture.Json(name), (HttpStatusCode)Fixture(name).Status);

  private static HttpClient Http(RecordingHandler handler) =>
      new(new EpochHandler(handler)) { BaseAddress = new Uri("https://example.test") };

  private static ApiMembershipPurchaseTransport Transport(HttpClient http) => new(new VouchaApiClient(http), Epoch);

  private static void AssertRequest(RecordingHandler handler, string fixture)
  {
    var request = Assert.Single(handler.Requests);
    var expected = Fixture(fixture);
    Assert.Equal(expected.Method, request.Method?.Method);
    Assert.Equal(expected.Path, request.PathAndQuery);
    if (expected.RequestBody is not { } body) Assert.Null(request.Body);
    else Assert.True(JsonElement.DeepEquals(body, JsonSerializer.Deserialize<JsonElement>(request.Body!)));
  }

  private sealed class EpochHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Assert.True(request.Options.TryGetValue(ClientMetadataHandler.ExpectedSessionEpoch, out var epoch));
      Assert.Equal(Epoch, epoch);
      return base.SendAsync(request, cancellationToken);
    }
  }
}
