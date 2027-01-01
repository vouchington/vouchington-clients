using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Content;

public sealed class DeliveryReportsTests
{
  private static readonly ReportableNote First = new("first", "sender", "Untrusted original");

  [Fact]
  public void TrackedDeliveryKeepsOriginalEpochAndCanStopObserving()
  {
    var session = new DeletionSessionStore();
    session.Change("viewer", 1);
    var reports = new DeliveryReports(session);
    var report = Assert.IsType<DeliveryReport>(reports.Track(First));
    int updates = 0;
    void Refresh(object? sender, EventArgs args) => updates++;
    report.SessionChanged += Refresh;
    session.Change("viewer", 2);
    Assert.Equal(1, updates);
    Assert.False(report.IsCurrent);
    Assert.NotSame(report, reports.For(First));
    report.SessionChanged -= Refresh;
    session.Change("viewer", 3);
    Assert.Equal(1, updates);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task SessionFailureReleasesThePendingReport(bool unauthorized)
  {
    var report = new DeliveryReports(new ConfirmationSessionStore()).For(First)!;
    using var handler = new SessionFailure(unauthorized);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    Assert.False(await report.SubmitAsync(
        new VouchaApiClient(http), "spam", null, "proof", TestContext.Current.CancellationToken));
    Assert.True(report.CanSubmit);
    Assert.False(report.Submitted);
  }

  [Theory]
  [InlineData(400, "extracted.auth.mfaStep.unableToVerifyPleaseTryAgain_b7979b96")]
  [InlineData(400, "shared.experienceForm.submitInvalid", "INVALID_INPUT")]
  [InlineData(422, "shared.experienceForm.submitInvalid")]
  [InlineData(429, "shared.rateLimit.retryLater")]
  [InlineData(502, "extracted.communities.personalEvals.unavailable")]
  [InlineData(503, "extracted.communities.personalEvals.unavailable")]
  [InlineData(504, "extracted.communities.personalEvals.unavailable")]
  [InlineData(408, "extracted.auth.loginForm.unableToConnectPleaseTryAgain_a2f03233")]
  [InlineData(403, null)]
  [InlineData(500, null)]
  public async Task MapsOnlyKnownReportRefusals(int status, string? key, string? code = null)
  {
    var report = new DeliveryReports(new ConfirmationSessionStore()).For(First)!;
    var body = code is null ? """{"message":"private detail"}""" : JsonSerializer.Serialize(new { code });
    using var handler = new RecordingHandler(body, (HttpStatusCode)status);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    Assert.False(await report.SubmitAsync(
        new VouchaApiClient(http), "spam", null, "proof", TestContext.Current.CancellationToken));
    Assert.Equal(key, report.FailureKey?.Value);
    Assert.True(report.CanSubmit);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ConnectionFailureAndTimeoutRemainVisible(bool timeout)
  {
    Exception error = timeout ? new TaskCanceledException("private", new TimeoutException()) : new HttpRequestException();
    var report = new DeliveryReports(new ConfirmationSessionStore()).For(First)!;
    using var handler = new FailureHandler(error);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    Assert.False(await report.SubmitAsync(
        new VouchaApiClient(http), "spam", null, "proof", TestContext.Current.CancellationToken));
    Assert.Equal(UiMessageKey.ExtractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233, report.FailureKey);
    Assert.True(report.CanSubmit);
  }

  [Fact]
  public async Task DeliberateCancellationDoesNotSetAnError()
  {
    var report = new DeliveryReports(new ConfirmationSessionStore()).For(First)!;
    using var handler = new FailureHandler(new OperationCanceledException());
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => report.SubmitAsync(
        new VouchaApiClient(http), "spam", null, "proof", TestContext.Current.CancellationToken));
    Assert.Null(report.FailureKey);
    Assert.True(report.CanSubmit);
  }

  private sealed class FailureHandler(Exception error) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromException<HttpResponseMessage>(error);
  }

  private sealed class SessionFailure(bool unauthorized) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromException<HttpResponseMessage>(unauthorized ? new UnauthorizedAccessException() : new InvalidDataException());
  }

  [Fact]
  public async Task SendsOnlyReporterCommentAndScopesSuccessToOneDelivery()
  {
    var session = new ConfirmationSessionStore();
    var reports = new DeliveryReports(session);
    var first = reports.For(First)!;
    var second = reports.For(First with { DeliveryId = "second" })!;
    using var handler = new RecordingHandler("", HttpStatusCode.NoContent);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var api = new VouchaApiClient(http);
    var token = TestContext.Current.CancellationToken;

    Assert.False(await first.SubmitAsync(api, "spam", null, " ", token));
    Assert.Equal(UiMessageKey.ExtractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96, first.FailureKey);
    Assert.True(await first.SubmitAsync(api, "spam", "  own comment  ", "proof", token));
    Assert.True(reports.For(First)!.Submitted);
    Assert.Null(first.FailureKey);
    Assert.False(second.Submitted);
    Assert.False(await first.SubmitAsync(api, "spam", null, "proof", token));
    var request = Assert.Single(handler.Requests);
    Assert.Equal("/api/v1/reports", request.PathAndQuery);
    Assert.Equal(HttpMethod.Post, request.Method);
    Assert.DoesNotContain(First.Preview, request.Body);
    using var body = JsonDocument.Parse(request.Body!);
    Assert.Equal("user", body.RootElement.GetProperty("entityType").GetString());
    Assert.Equal("sender", body.RootElement.GetProperty("entityId").GetString());
    Assert.Equal("first", body.RootElement.GetProperty("deliveryId").GetString());
    Assert.Equal("proof", body.RootElement.GetProperty("cf_turnstile_response").GetString());
    Assert.Equal("own comment", body.RootElement.GetProperty("note").GetString());
    Assert.True(await second.SubmitAsync(api, "spam", null, "fresh", token));
    Assert.DoesNotContain(First.Preview, handler.RequestBody);
    Assert.Equal(2, handler.Requests.Count);
  }

  [Fact]
  public async Task RejectsStaleTargetAfterAccountChangeAndReleasesAfterRefusal()
  {
    var session = new ConfirmationSessionStore();
    var reports = new DeliveryReports(session);
    Assert.Null(reports.For(First with { SenderId = "account-a" }));
    var first = reports.For(First)!;
    using var handler = new RecordingHandler("{}", HttpStatusCode.Forbidden);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var api = new VouchaApiClient(http);
    var token = TestContext.Current.CancellationToken;
    Assert.False(await first.SubmitAsync(api, "spam", null, "proof", token));
    Assert.True(first.CanSubmit);
    session.Change("new");
    Assert.False(await first.SubmitAsync(api, "spam", null, "fresh", token));
    Assert.Single(handler.Requests);
    Assert.NotSame(first, reports.For(First));
    session.Change(null);
    Assert.Null(reports.For(First));
  }

  [Fact]
  public async Task BlocksOverlappingSubmissionsAndDiscardsSuccessForPreviousAccount()
  {
    var session = new ConfirmationSessionStore();
    var reports = new DeliveryReports(session);
    var report = reports.For(First)!;
    using var handler = new HeldResponse();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var api = new VouchaApiClient(http);
    var token = TestContext.Current.CancellationToken;
    var pending = report.SubmitAsync(api, "spam", null, "proof", token);
    await handler.Started.Task.WaitAsync(token);
    Assert.False(await reports.For(First)!.SubmitAsync(api, "spam", null, "again", token));
    session.Change("new");
    handler.Release.SetResult();
    Assert.False(await pending);
    Assert.False(report.Submitted);
    Assert.False(reports.For(First)!.Submitted);
  }

  private sealed class HeldResponse : HttpMessageHandler
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Started.SetResult();
      await Release.Task.WaitAsync(cancellationToken);
      return new HttpResponseMessage(HttpStatusCode.NoContent) { RequestMessage = request };
    }
  }
}
