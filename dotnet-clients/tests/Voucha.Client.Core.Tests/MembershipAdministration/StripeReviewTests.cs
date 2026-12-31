using System.Net;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.MembershipAdministration;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.MembershipAdministration;

public sealed class StripeReviewTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;
  private static string Body(string id) => ApiFixtureLoader.LoadResponse($"native.admin.stripe-reviews.{id}");
  private static readonly StripeCaseDraft Draft = new("price_fixture_pro", "USD", "1250", "2026-11-01 00:00:00", "2026-12-01 00:00:00");

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task PaginatesAndPostsOnlyTheConfirmedDecision(bool create)
  {
    var handler = new RecordingHandler([new(Body("page")), new(Body("after")), new(Body("detail")),
        new(Body(create ? "reversal" : "dismiss"))]);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var model = new StripeReviewsViewModel(new VouchaApiClient(http), new Store());
    await model.LoadAsync(cancellationToken: Token);
    var cursor = Assert.IsType<string>(model.After);
    await model.LoadAsync(true, Token);
    Assert.Contains("after=" + cursor, handler.PathAndQuery, StringComparison.Ordinal);
    Assert.Null(model.After);
    var row = Assert.Single(model.Rows);
    await model.SelectAsync(row, Token);
    Assert.Equal(row, model.Detail);
    model.PrepareDismissal();
    model.Cancel();
    await model.ConfirmAsync(Token);
    Assert.Equal(3, handler.Requests.Count);
    if (create) model.PrepareReversal(Draft);
    else model.PrepareDismissal();
    await model.ConfirmAsync(Token);
    await model.ConfirmAsync(Token);
    var sent = Assert.Single(handler.Requests, request => request.Method == HttpMethod.Post);
    Assert.Equal($"/api/v1/admin/membership-stripe-purchase-collision-reviews/{row.Id}/disposition", sent.PathAndQuery);
    var body = JsonNode.Parse(sent.Body!)!.AsObject();
    if (create)
    {
      Assert.Equal(1250, body["amount"]!["amount"]!.GetValue<int>());
      Assert.Equal("usd", body["amount"]!["currency"]!.GetValue<string>());
      Assert.Equal("2026-11-01T00:00:00Z", body["period_started_at"]!.GetValue<string>());
      Assert.Equal("2026-12-01T00:00:00Z", body["period_ends_at"]!.GetValue<string>());
      Assert.Equal("price_fixture_pro", body["stripe_price_id"]!.GetValue<string>());
    }
    else Assert.Empty(body);
    Assert.Equal(create ? UiMessageKey.SharedMembershipStripeReviewCaseCreated : UiMessageKey.SharedMembershipStripeReviewDismissed, model.Notice?.Key);
    Assert.Empty(model.Rows);
  }

  [Fact]
  public async Task ReviewKeepsTheInvoiceLineageUntilTheAdministratorLeaves()
  {
    var handler = new RecordingHandler([new(Body("page")), new(Body("detail"))]);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var model = new StripeReviewsViewModel(new VouchaApiClient(http), new Store());
    await model.LoadAsync(cancellationToken: Token);
    await model.SelectAsync(Assert.Single(model.Rows), Token);
    var review = Assert.IsType<StripePurchaseReview>(model.Detail);
    Assert.Equal("70000000-0000-7000-8000-000000008412", review.MembershipSourceId);
    Assert.Equal("70000000-0000-7000-8000-000000008413", review.MembershipProviderLineageId);
    Assert.Equal("70000000-0000-7000-8000-000000008414", review.MembershipLineageBindingId);
    Assert.Equal(new DateTimeOffset(2026, 11, 18, 12, 30, 0, TimeSpan.Zero), review.CollisionAt);
    Assert.Equal(3, review.InvoiceLineCount);
    Assert.Equal(2, review.MappedMembershipLineCount);

    model.PrepareReversal(Draft);
    model.Invalidate();
    await model.ConfirmAsync(Token);
    Assert.Empty(model.Rows);
    Assert.Null(model.Detail);
    Assert.Null(model.Decision);
    Assert.Null(model.Reversal);
    Assert.Equal(2, handler.Requests.Count);
  }

  [Fact]
  public async Task RejectsInvalidReversalAndPreviousAdministratorSession()
  {
    var handler = new RecordingHandler([new(Body("page")), new(Body("detail"))]);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var store = new Store();
    var model = new StripeReviewsViewModel(new VouchaApiClient(http), store);
    await model.LoadAsync(cancellationToken: Token);
    await model.SelectAsync(Assert.Single(model.Rows), Token);
    foreach (var invalid in new[] { Draft with { Amount = "0" }, Draft with { Currency = "€" },
        Draft with { Start = Draft.End }, Draft with { Price = "" }, Draft with { Amount = "9007199254740992" } })
    {
      model.PrepareReversal(invalid);
      Assert.Equal(UiMessageKey.SharedMembershipStripeReviewInvalid, model.Notice?.Key);
      await model.ConfirmAsync(Token);
    }
    model.PrepareReversal(Draft);
    store.Current = new(new User("other", "other", Roles: ["administrator"]));
    await model.ConfirmAsync(Token);
    Assert.Equal(2, handler.Requests.Count);
    Assert.False(StripeReviewsViewModel.CanReview(new(new User("mod", "mod", Roles: ["moderator"]))));
  }

  [Theory]
  [InlineData(HttpStatusCode.BadRequest, "INVALID_INPUT", true)]
  [InlineData(HttpStatusCode.Conflict, "CONFLICT", false)]
  [InlineData(HttpStatusCode.Forbidden, "OTHER", false)]
  [InlineData(HttpStatusCode.UnprocessableEntity, "OTHER", false)]
  [InlineData(HttpStatusCode.RequestTimeout, "TIMEOUT", false)]
  [InlineData(HttpStatusCode.ServiceUnavailable, "CONFLICT", false)]
  public async Task CorrectablePriceFailurePreservesOnlyTheReviewForEditing(HttpStatusCode status, string code, bool editable)
  {
    var handler = new RecordingHandler([new(Body("page")), new(Body("detail")), new($"{{\"code\":\"{code}\"}}", status)]);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var model = new StripeReviewsViewModel(new VouchaApiClient(http), new Store());
    await model.LoadAsync(cancellationToken: Token);
    var row = Assert.Single(model.Rows);
    await model.SelectAsync(row, Token);
    model.PrepareReversal(Draft with { Price = "price_wrong" });
    await model.ConfirmAsync(Token);
    Assert.Equal(editable ? row : null, model.Detail);
    Assert.Null(model.Decision);
    Assert.Null(model.Reversal);
    var expected = status switch
    {
      HttpStatusCode.BadRequest => UiMessageKey.SharedMembershipStripeReviewInvalid,
      HttpStatusCode.Conflict => UiMessageKey.SharedMembershipStripeReviewDuplicate,
      HttpStatusCode.Forbidden or HttpStatusCode.UnprocessableEntity => UiMessageKey.NativeSwiftModerationReportsActionFailed,
      _ => UiMessageKey.SharedMembershipStripeReviewUnknown,
    };
    Assert.Equal(expected, model.Notice?.Key);
    await model.ConfirmAsync(Token);
    Assert.Single(handler.Requests, request => request.Method == HttpMethod.Post);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task MissingReviewIsRemovedOnReadOrDecision(bool write)
  {
    var missing = new RecordedResponse("{}", HttpStatusCode.NotFound);
    var handler = new RecordingHandler([new(Body("page")), write ? new(Body("detail")) : missing, missing]);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var model = new StripeReviewsViewModel(new VouchaApiClient(http), new Store());
    await model.LoadAsync(cancellationToken: Token);
    await model.SelectAsync(Assert.Single(model.Rows), Token);
    model.PrepareDismissal();
    await model.ConfirmAsync(Token);
    Assert.Null(model.Detail);
    Assert.Empty(model.Rows);
    Assert.Equal(UiMessageKey.SharedMembershipStripeReviewUnavailable, model.Notice?.Key);
    Assert.Equal(write ? 3 : 2, handler.Requests.Count);
  }

  [Fact]
  public async Task UnmappedRefusalsReachTheAdministratorOnReadsAndDecisions()
  {
    var refusal = new RecordedResponse("""{"code":"OTHER","message":"Fixture refusal"}""", HttpStatusCode.UnprocessableEntity);
    var handler = new RecordingHandler([refusal, new(Body("page")), refusal, new(Body("detail")), refusal]);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var model = new StripeReviewsViewModel(new VouchaApiClient(http), new Store());
    await model.LoadAsync(cancellationToken: Token);
    Assert.Equal("Fixture refusal", model.Notice?.VerbatimValue);
    await model.LoadAsync(cancellationToken: Token);
    var row = Assert.Single(model.Rows);
    await model.SelectAsync(row, Token);
    Assert.Equal("Fixture refusal", model.Notice?.VerbatimValue);
    await model.SelectAsync(row, Token);
    model.PrepareDismissal();
    await model.ConfirmAsync(Token);
    Assert.Equal("Fixture refusal", model.Notice?.VerbatimValue);
    Assert.Null(model.Detail);
  }

  [Fact]
  public async Task ConflictingReceiptRequiresFreshDetail()
  {
    var handler = new RecordingHandler([new(Body("page")), new(Body("detail")), new(Body("dismiss")), new(Body("detail"))]);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var model = new StripeReviewsViewModel(new VouchaApiClient(http), new Store());
    await model.LoadAsync(cancellationToken: Token);
    var row = Assert.Single(model.Rows);
    await model.SelectAsync(row, Token);
    model.PrepareReversal(Draft);
    await model.ConfirmAsync(Token);
    Assert.Equal(UiMessageKey.SharedMembershipStripeReviewUnknown, model.Notice?.Key);
    Assert.Null(model.Detail);
    await model.ConfirmAsync(Token);
    await model.SelectAsync(row, Token);
    Assert.Equal(row, model.Detail);
    Assert.Equal(HttpMethod.Get, handler.Method);
  }

  private sealed class Store : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; set; } = new(new User("admin", "admin", Roles: ["administrator"]));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
