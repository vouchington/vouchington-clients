using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.NativeBilling;

public sealed partial class ApiMembershipPurchaseTransportTests
{
  private const string Tickets = "native.memberships.microsoft.service-tickets.default";
  private static JsonElement Launch => MembershipFixture.Decode<NativeMembershipPurchaseIntentResponse>(
      "native.memberships.purchase-intent.microsoft.default").PurchaseIntent.Launch;

  [Fact]
  public async Task WindowsKeysUseMatchingTicketsAndTheServerPublisherId()
  {
    using var handler = Response(Tickets);
    using var http = Http(handler);
    var store = new StoreKeys();
    var evidence = await Transport(http).CreateMicrosoftEvidenceAsync(
        Launch, store, new TicketClock(), TestContext.Current.CancellationToken);
    AssertRequest(handler, Tickets);
    Assert.Equal(2, store.Calls.Count);
    Assert.Equal(("fixture-collections-ticket", "00000000-0000-7000-8000-000000000001"), store.Calls[0]);
    Assert.Equal(("fixture-purchase-ticket", "00000000-0000-7000-8000-000000000001"), store.Calls[1]);
    var expected = Request<NativeMembershipVerificationSubmission>("native.memberships.verification.pending.microsoft");
    Assert.True(JsonElement.DeepEquals(expected.Evidence, evidence));
  }

  [Theory]
  [InlineData("kind", "google_play")]
  [InlineData("product_id", " ")]
  [InlineData("sku_id", 10)]
  public async Task InvalidWindowsLaunchDoesNotRequestServiceTickets(string field, object value)
  {
    var fields = Launch.Deserialize<Dictionary<string, object>>()!;
    fields[field] = value;
    using var handler = Response(Tickets);
    using var http = Http(handler);
    await Assert.ThrowsAsync<ArgumentException>(() => Transport(http).CreateMicrosoftEvidenceAsync(
        JsonSerializer.SerializeToElement(fields), new StoreKeys(), new TicketClock(), TestContext.Current.CancellationToken));
    Assert.Empty(handler.Requests);
  }

  [Theory]
  [InlineData("fixture-collections-ticket")]
  [InlineData("fixture-purchase-ticket")]
  [InlineData("00000000-0000-7000-8000-000000000001")]
  [InlineData("2027-01-01T00:00:00.000Z")]
  public async Task IncompleteTicketPairNeverReachesWindows(string remove)
  {
    using var handler = new RecordingHandler(MembershipFixture.Json(Tickets).Replace(remove, "", StringComparison.Ordinal));
    using var http = Http(handler);
    var store = new StoreKeys();
    var error = await Assert.ThrowsAsync<VouchaApiDecodeException>(() => Transport(http).CreateMicrosoftEvidenceAsync(
        Launch, store, new TicketClock(), TestContext.Current.CancellationToken));
    Assert.Single(handler.Requests);
    Assert.Empty(store.Calls);
    Assert.DoesNotContain("fixture-", error.ToString(), StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ExpiredTicketRefreshStartsBothExchangesOver(bool duringFirst)
  {
    var original = MembershipFixture.Json(Tickets);
    var fresh = original.Replace("fixture-", "fresh-", StringComparison.Ordinal)
        .Replace("2027-01-01", "2027-01-02", StringComparison.Ordinal);
    using var handler = new RecordingHandler(
    [
      new RecordedResponse(original, HttpStatusCode.OK),
      new RecordedResponse(fresh, HttpStatusCode.OK),
    ]);
    using var http = Http(handler);
    var clock = new TicketClock { Expired = !duringFirst };
    var store = new StoreKeys { OnCollections = () => clock.Expired = true };
    var evidence = await Transport(http).CreateMicrosoftEvidenceAsync(
        Launch, store, clock, TestContext.Current.CancellationToken);

    Assert.Equal(2, handler.Requests.Count);
    Assert.Equal(duringFirst ? 3 : 2, store.Calls.Count);
    Assert.Equal("fresh-collections-ticket", store.Calls[^2].Item1);
    Assert.Equal("fresh-purchase-ticket", store.Calls[^1].Item1);
    Assert.Equal("fresh-collections-store-id-key", evidence.GetProperty("collections_store_id_key").GetString());
  }

  [Fact]
  public async Task UnexpectedTicketStatusNeverDisclosesResponseBody()
  {
    using var handler = new RecordingHandler(MembershipFixture.Json(Tickets), HttpStatusCode.Accepted);
    using var http = Http(handler);
    var store = new StoreKeys();
    var error = await Assert.ThrowsAsync<VouchaApiException>(() => Transport(http).CreateMicrosoftEvidenceAsync(
        Launch, store, new TicketClock(), TestContext.Current.CancellationToken));
    Assert.Single(handler.Requests);
    Assert.Empty(store.Calls);
    Assert.DoesNotContain("fixture-", error.ToString(), StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task TicketDeadlineIsCheckedBeforeEachCall(bool duringFirst)
  {
    using var handler = Response(Tickets);
    using var http = Http(handler);
    var clock = new TicketClock { Expired = !duringFirst };
    var store = new StoreKeys { OnCollections = () => clock.Expired = true };
    var error = await Assert.ThrowsAsync<MicrosoftServiceTicketsExpiredException>(() => Transport(http).CreateMicrosoftEvidenceAsync(
        Launch, store, clock, TestContext.Current.CancellationToken));
    Assert.Equal(2, handler.Requests.Count);
    Assert.DoesNotContain("fixture-", error.ToString(), StringComparison.Ordinal);
    Assert.Equal(duringFirst ? 1 : 0, store.Calls.Count);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task SignOutDiscardsEvenLateSuccessfulKeys(bool duringFirst)
  {
    using var handler = Response(Tickets);
    using var http = Http(handler);
    using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    var store = new StoreKeys();
    if (duringFirst) store.OnCollections = lifetime.Cancel;
    else store.OnPurchase = lifetime.Cancel;
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
        Transport(http).CreateMicrosoftEvidenceAsync(Launch, store, new TicketClock(), lifetime.Token));
    Assert.Equal(duringFirst ? 1 : 2, store.Calls.Count);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task FailedSecondKeyDoesNotReturnPartialEvidenceOrLeakProviderErrors(bool throws)
  {
    using var handler = Response(Tickets);
    using var http = Http(handler);
    var store = new StoreKeys { Purchase = "" };
    if (throws) store.OnPurchase = () => throw new IOException("fixture-sensitive-provider-error");
    var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Transport(http).CreateMicrosoftEvidenceAsync(
        Launch, store, new TicketClock(), TestContext.Current.CancellationToken));
    Assert.DoesNotContain("fixture-", error.ToString(), StringComparison.Ordinal);
    Assert.Equal(2, store.Calls.Count);
  }

  private sealed class TicketClock : TimeProvider
  {
    public bool Expired { get; set; }

    public override DateTimeOffset GetUtcNow() =>
        new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero).AddSeconds(Expired ? 0 : -1);
  }

  private sealed partial class StoreKeys : IMicrosoftStoreKeyProvider
  {
    public List<(string, string)> Calls { get; } = [];
    public Action? OnCollections { get; set; }
    public Action? OnPurchase { get; set; }
    public string Purchase { get; init; } = "fixture-purchase-store-id-key";

    public Task<string> GetCustomerCollectionsIdAsync(string ticket, string publisherUserId, CancellationToken cancellationToken)
    {
      Calls.Add((ticket, publisherUserId));
      OnCollections?.Invoke();
      return Task.FromResult(ticket == "fresh-collections-ticket" ? "fresh-collections-store-id-key" : "fixture-collections-store-id-key");
    }

    public Task<string> GetCustomerPurchaseIdAsync(string ticket, string publisherUserId, CancellationToken cancellationToken)
    {
      Calls.Add((ticket, publisherUserId));
      OnPurchase?.Invoke();
      return Task.FromResult(Purchase);
    }
  }
}
