using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Content;

public sealed class DeliveryReportsTests
{
  private static readonly ReportableNote First = new("first", "sender", "Untrusted original");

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
    Assert.True(await first.SubmitAsync(api, "spam", "  own comment  ", "proof", token));
    Assert.True(reports.For(First)!.Submitted);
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
