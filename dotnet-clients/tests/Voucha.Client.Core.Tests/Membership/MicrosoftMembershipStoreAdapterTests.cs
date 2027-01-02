using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.NativeBilling;
using Xunit;

namespace Voucha.Client.Core.Tests.NativeBilling;

public sealed partial class ApiMembershipPurchaseTransportTests
{
  private const string Product = "9NBLGGH4V0Q1";
  private const string StoreSku = Product + "/0010";

  [Theory]
  [InlineData(MicrosoftPurchaseStatus.Succeeded)]
  [InlineData(MicrosoftPurchaseStatus.AlreadyPurchased)]
  public async Task WindowsCheckoutBuysByProductAndVerifiesTheLaunchSku(MicrosoftPurchaseStatus status)
  {
    using var handler = Response(Tickets);
    using var http = Http(handler);
    var store = new StoreKeys { Result = status };
    var adapter = new MicrosoftMembershipStoreAdapter(store, Transport(http), new TicketClock());
    var purchase = await adapter.PurchaseAsync(Launch, TestContext.Current.CancellationToken);

    Assert.Equal([Product], store.Queried);
    Assert.Equal([Product], store.Purchased);
    Assert.True(purchase.SheetRequested);
    Assert.Null(purchase.TransactionIdentity);
    var expected = Request<NativeMembershipVerificationSubmission>("native.memberships.verification.pending.microsoft");
    Assert.True(JsonElement.DeepEquals(expected.Evidence, purchase.Evidence));
  }

  [Theory]
  [InlineData(MicrosoftPurchaseStatus.NetworkError)]
  [InlineData(MicrosoftPurchaseStatus.ServerError)]
  [InlineData(MicrosoftPurchaseStatus.Unknown)]
  [InlineData((MicrosoftPurchaseStatus)99)]
  [InlineData(MicrosoftPurchaseStatus.Succeeded)]
  [InlineData(MicrosoftPurchaseStatus.AlreadyPurchased)]
  [InlineData(MicrosoftPurchaseStatus.Succeeded, true)]
  public async Task UncertainPaymentReconcilesOnExplicitRetryWithoutAnotherSheet(
      MicrosoftPurchaseStatus status, bool timeout = false)
  {
    using var handler = Response(Tickets);
    using var http = new HttpClient(new EpochHandler(new TimeoutOnceHandler(handler, timeout)))
    {
      BaseAddress = new Uri("https://example.test"),
    };
    var store = new StoreKeys { Result = status };
    var adapter = new MicrosoftMembershipStoreAdapter(store, Transport(http), new TicketClock());
    var harness = Harness.Created("native.memberships.purchase-intent.microsoft.default");
    var session = new MembershipPurchaseSession(harness.Transport, adapter, harness.Outbox,
        harness.Keys, harness.Clock, TestContext.Current.CancellationToken);
    var plan = MembershipFixture.Decode<MembershipPlansResponse>("native.memberships.plans.default")
        .Products.Single(row => row.Providers.Any(provider => provider.Provider == "microsoft_store"));
    // The published plan and intent have separate example canonical IDs. Model a matching selection.
    var id = harness.Transport.IntentProductId;
    Task<MembershipPurchaseOutcome> Buy() => session.PurchaseAsync(id, "microsoft_store",
        NativeMembershipStore.MicrosoftStore, [plan with { Id = id }], harness.Empty, TestContext.Current.CancellationToken);

    if (status == MicrosoftPurchaseStatus.Succeeded && !timeout)
      store.OnCollections = () => throw new IOException("fixture-sensitive-collections");
    if (status == MicrosoftPurchaseStatus.AlreadyPurchased)
      store.OnPurchase = () => throw new IOException("fixture-sensitive-purchase");

    var error = await Assert.ThrowsAsync<MicrosoftStoreReconciliationException>(Buy);
    Assert.DoesNotContain("fixture-sensitive", error.ToString(), StringComparison.Ordinal);
    Assert.Equal(store.OnCollections is null && store.OnPurchase is null ? 0 : 1, handler.Requests.Count);
    store.OnCollections = null;
    store.OnPurchase = null;
    Assert.Empty(harness.Transport.VerificationBodies);
    Assert.Single(store.Purchased);
    store.Owned = StoreSku;
    var verified = MembershipFixture.Decode<NativeMembershipVerificationResponse>("native.memberships.verification.pending.microsoft");
    harness.Transport.Submissions.Enqueue(new(MembershipVerificationKind.Created,
        verified with { Verification = verified.Verification with { Status = "verified" } }));
    var outcome = await Buy();

    Assert.False(outcome.SheetRequested);
    Assert.Equal("verified", outcome.VerificationStatus);
    Assert.Equal([Product, Product], store.Queried);
    Assert.Equal([Product], store.Purchased);
    Assert.Equal(["idem-1", "idem-1"], harness.Transport.IntentBodies.Select(body => body.IdempotencyKey));
    Assert.Equal("idem-1", Assert.Single(harness.Transport.VerificationBodies).IdempotencyKey);
  }

  [Fact]
  public void ExpiredOrUnrelatedLicensesDoNotBlockResubscription()
  {
    Assert.Null(MicrosoftMembershipStoreAdapter.ActiveSubscriptionSku(Product, []));
    Assert.Null(MicrosoftMembershipStoreAdapter.ActiveSubscriptionSku(Product, [(StoreSku, false), (Product + "2/0010", true)]));
    Assert.Equal(StoreSku, MicrosoftMembershipStoreAdapter.ActiveSubscriptionSku(Product, [(StoreSku, true)]));
    Assert.Throws<MicrosoftStoreReconciliationException>(() =>
        MicrosoftMembershipStoreAdapter.ActiveSubscriptionSku(Product, [(StoreSku, true), (Product + "/0002", true)]));
    Assert.Throws<MicrosoftStoreReconciliationException>(() =>
        MicrosoftMembershipStoreAdapter.ActiveSubscriptionSku(Product, [("", true)]));
  }

  [Theory]
  [InlineData("9NBLGGH4V0Q1/0011")]
  [InlineData("9NBLGGH4V0Q2/0010")]
  [InlineData(null)]
  public async Task DifferentSkuOrFailedOwnershipLookupStopsBeforeCheckout(string? owned)
  {
    using var handler = Response(Tickets);
    using var http = Http(handler);
    var store = new StoreKeys { Owned = owned, FailCollection = owned is null };
    var adapter = new MicrosoftMembershipStoreAdapter(store, Transport(http), new TicketClock());
    await Assert.ThrowsAsync<MicrosoftStoreReconciliationException>(() =>
        adapter.PurchaseAsync(Launch, TestContext.Current.CancellationToken));
    Assert.Empty(handler.Requests);
    Assert.Empty(store.Purchased);
  }

  [Fact]
  public async Task UserDecliningPurchaseSkipsTicketsAndVerification()
  {
    using var handler = Response(Tickets);
    using var http = Http(handler);
    var store = new StoreKeys { Result = MicrosoftPurchaseStatus.NotPurchased };
    var adapter = new MicrosoftMembershipStoreAdapter(store, Transport(http), new TicketClock());
    await Assert.ThrowsAsync<OperationCanceledException>(() => adapter.PurchaseAsync(Launch, TestContext.Current.CancellationToken));
    Assert.Single(store.Purchased);
    Assert.Empty(handler.Requests);
  }

  [Fact]
  public async Task ConcurrentAttemptAndAccountChangeCannotOpenAnotherSheet()
  {
    using var handler = Response(Tickets);
    using var http = Http(handler);
    var pending = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
    var store = new StoreKeys { Collection = pending.Task };
    var adapter = new MicrosoftMembershipStoreAdapter(store, Transport(http), new TicketClock());
    using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    var first = adapter.PurchaseAsync(Launch, lifetime.Token);
    await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.PurchaseAsync(Launch, lifetime.Token));
    await lifetime.CancelAsync();
    pending.SetResult(null);
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
    Assert.Single(store.Queried);
    Assert.Empty(store.Purchased);
    Assert.Empty(handler.Requests);
  }

  private sealed class TimeoutOnceHandler(HttpMessageHandler inner, bool timeout) : DelegatingHandler(inner)
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (!timeout) return base.SendAsync(request, cancellationToken);
      timeout = false;
      throw new TaskCanceledException("fixture-sensitive-timeout");
    }
  }

  private sealed partial class StoreKeys : IMicrosoftPurchaseContext
  {
    public List<string> Queried { get; } = [];
    public List<string> Purchased { get; } = [];
    public string? Owned { get; set; }
    public bool FailCollection { get; init; }
    public Task<string?>? Collection { get; init; }
    public MicrosoftPurchaseStatus Result { get; init; }

    public Task<string?> OwnedSubscriptionAsync(string productId, CancellationToken cancellationToken)
    {
      Queried.Add(productId);
      if (FailCollection) throw new MicrosoftStoreReconciliationException();
      return Collection ?? Task.FromResult(Owned);
    }

    public Task<MicrosoftPurchaseStatus> RequestPurchaseAsync(string productId, CancellationToken cancellationToken)
    {
      Purchased.Add(productId);
      if (Result == MicrosoftPurchaseStatus.Unknown) throw new IOException("Lost purchase result");
      return Task.FromResult(Result);
    }
  }
}
