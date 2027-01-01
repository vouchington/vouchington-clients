using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.MembershipAdministration;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.MembershipAdministration;

public sealed class MembershipRefundReviewTests
{
  private const string Member = "019fafb8-a44c-73e2-890a-497ff3dd27a6";
  private static string Open => ApiFixtureLoader.LoadResponse("web.memberships.refundable-charges.default");

  [Theory]
  [InlineData("refunded_outside_app")]
  [InlineData("lost_dispute")]
  [InlineData("paid_by_other_means")]
  public async Task OnlyCurrentOperationWithExplicitReasonCanClose(string reason)
  {
    using var handler = new RecordingHandler([new(Open), new(Open), new("", HttpStatusCode.NoContent), new(Open)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new MembershipRefundReview(new VouchaApiClient(http), new Session());
    await model.LoadAsync(Member);
    var stale = Assert.Single(model.Operations);
    Assert.Equal("/api/v1/memberships/refundable-charges?user_id=" + Member, handler.PathAndQuery);
    await model.LoadAsync("another");
    var operation = Assert.Single(model.Operations);
    await model.CloseAsync(stale, reason);
    await model.CloseAsync(operation, "");
    Assert.Equal(2, handler.Requests.Count);
    await model.CloseAsync(operation, reason);
    Assert.Equal(UiMessageKey.SharedMembershipRefundClosed, model.Message);
    Assert.Equal(4, handler.Requests.Count);
    Assert.Empty(model.Operations);
    await model.CloseAsync(operation, reason);
    var post = Assert.Single(handler.Requests, r => r.Method == HttpMethod.Post);
    Assert.Equal("/api/v1/memberships/refund-operations/" + operation.Id + "/resolution", post.PathAndQuery);
    Assert.Equal(JsonSerializer.Serialize(new { reason }), post.Body);
  }

  [Fact]
  public async Task ReturningToAMemberDoesNotReopenAConfirmedOperation()
  {
    using var handler = new RecordingHandler([
        new(Open), new("", HttpStatusCode.NoContent), new(Open), new(Open), new(Open), new(Open)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    var model = new MembershipRefundReview(client, new Session());
    await model.LoadAsync(Member);
    await model.CloseAsync(Assert.Single(model.Operations), "lost_dispute");
    await model.LoadAsync("another");
    Assert.Single(model.Operations);
    await model.LoadAsync(Member);
    Assert.Empty(model.Operations);
    var fresh = new MembershipRefundReview(client, new Session());
    await fresh.LoadAsync(Member);
    Assert.Single(fresh.Operations);
  }

  [Theory]
  [InlineData("MEMBERSHIP_REFUND_STOPPED", "shared.membershipRefundStopped")]
  [InlineData("MEMBERSHIP_REFUND_CLOSED", "shared.membershipRefundClosed")]
  [InlineData("MEMBERSHIP_REFUND_BUSY", "shared.membershipRefundBusy")]
  [InlineData("MEMBERSHIP_REFUND_COMPLETE", "shared.membershipRefundGone")]
  [InlineData("MEMBERSHIP_REFUND_NOT_FOUND", "shared.membershipRefundGone")]
  [InlineData("unknown", "shared.membershipRefundCloseFailed")]
  [InlineData(null, "shared.membershipRefundCloseFailed")]
  public async Task RefusalOrAmbiguousSuccessRequiresFreshRead(string? code, string message)
  {
    using var handler = new RecordingHandler([
      new(Open), new(JsonSerializer.Serialize(new { code }), code is null ? HttpStatusCode.OK : HttpStatusCode.Conflict),
      new("{}", HttpStatusCode.BadGateway), new(Open)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new MembershipRefundReview(new VouchaApiClient(http), new Session());
    await model.LoadAsync(Member);
    var operation = Assert.Single(model.Operations);
    await model.CloseAsync(operation, "lost_dispute");
    Assert.Equal(message, model.Message?.Value);
    Assert.Null(model.Refusal);
    Assert.Empty(model.Operations);
    await model.CloseAsync(operation, "lost_dispute");
    Assert.Equal(2, handler.Requests.Count);
    await model.LoadAsync(Member);
    Assert.Equal(UiMessageKey.ExtractedAdminMembershipRefundPanelChargesUnavailable, model.Message);
    await model.LoadAsync(Member);
    Assert.Null(model.Message);
    Assert.NotSame(operation, Assert.Single(model.Operations));
  }

  [Theory]
  [InlineData(HttpStatusCode.Unauthorized)]
  [InlineData(HttpStatusCode.Forbidden)]
  [InlineData(null)]
  public async Task AccessLossClearsVisibleRefundsAndRejectsStaleConfirmation(HttpStatusCode? status)
  {
    using var handler = new DeniedAfterFirstRead(status);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new MembershipRefundReview(new VouchaApiClient(http), new Session());
    await model.LoadAsync(Member);
    var row = Assert.Single(model.Operations);
    await model.LoadAsync(Member);
    Assert.Empty(model.Operations);
    Assert.Equal(UiMessageKey.ExtractedAdminMembershipRefundPanelChargesUnavailable, model.Message);
    await model.CloseAsync(row, "lost_dispute");
    Assert.Equal(2, handler.Calls);
  }

  [Fact]
  public async Task SessionChangeBeforeCloseDispatchDoesNotEscapeThePanel()
  {
    using var handler = new DeniedAfterFirstRead(null);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new MembershipRefundReview(new VouchaApiClient(http), new Session());
    await model.LoadAsync(Member);
    await model.CloseAsync(Assert.Single(model.Operations), "lost_dispute");
    Assert.Empty(model.Operations);
    Assert.False(model.Busy);
    Assert.Equal(UiMessageKey.SharedMembershipRefundCloseFailed, model.Message);
  }

  private sealed class DeniedAfterFirstRead(HttpStatusCode? status) : HttpMessageHandler
  {
    public int Calls { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (++Calls == 1) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Open) });
      if (status is null) throw new UnauthorizedAccessException();
      return Task.FromResult(new HttpResponseMessage(status.Value) { Content = new StringContent("{}") });
    }
  }

  [Fact]
  public async Task ChangingViewerOrLosingAdministratorAccessPreventsSubmission()
  {
    var session = new Session();
    using var handler = new RecordingHandler(Open);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new MembershipRefundReview(new VouchaApiClient(http), session);
    await model.LoadAsync(Member);
    var row = Assert.Single(model.Operations);
    session.Current = new(new User("admin", "admin", Roles: ["moderator"]));
    await model.CloseAsync(row, "lost_dispute");
    Assert.Empty(model.Operations);
    session.Current = new(new User("different", "other", Roles: ["administrator"]));
    await model.LoadAsync(Member);
    Assert.Single(handler.Requests);
    Assert.False(model.Authorized);
  }

  [Theory]
  [InlineData("""{"operations":null}""")]
  [InlineData("""{"operations":[null]}""")]
  public async Task InvalidRowsCannotBeSubmitted(string response)
  {
    using var handler = new RecordingHandler(response);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new MembershipRefundReview(new VouchaApiClient(http), new Session());
    await model.LoadAsync(Member);
    Assert.Empty(model.Operations);
    Assert.Equal(UiMessageKey.ExtractedAdminMembershipRefundPanelChargesUnavailable, model.Message);
  }

  [Fact]
  public async Task PendingSubmissionBlocksDuplicatesAndCannotReplaceAnotherMembersReview()
  {
    using var handler = new HeldResolution();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new MembershipRefundReview(new VouchaApiClient(http), new Session());
    await model.LoadAsync(Member);
    var row = Assert.Single(model.Operations);
    var sending = model.CloseAsync(row, "lost_dispute");
    await handler.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
    Assert.True(model.Busy);
    await model.CloseAsync(row, "lost_dispute");
    await model.LoadAsync(Member);
    Assert.Equal(2, handler.Calls);
    await model.LoadAsync("next");
    var fresh = Assert.Single(model.Operations);
    handler.Release.SetResult();
    await sending;
    Assert.Equal(3, handler.Calls);
    Assert.False(model.Busy);
    Assert.Equal("next", model.UserId);
    Assert.Same(fresh, Assert.Single(model.Operations));
    Assert.Null(model.Message);
  }

  private sealed class HeldResolution : HttpMessageHandler
  {
    internal int Calls { get; private set; }
    internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Calls++;
      if (request.Method == HttpMethod.Get) return new(HttpStatusCode.OK) { Content = new StringContent(Open) };
      Started.SetResult();
      await Release.Task;
      return new(HttpStatusCode.NoContent);
    }
  }

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; set; } = new(new User("admin", "admin", Roles: ["administrator"]));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
