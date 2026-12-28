using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.NativeBilling;
using Xunit;

namespace Voucha.Client.Core.Tests.NativeBilling;

internal sealed class TestEvidenceStorage : IMembershipEvidenceStorage
{
  internal Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
  internal bool DropWrites { get; set; }
  internal bool IgnoreRemoval { get; set; }
  internal Action? OnRead { get; set; }

  public Task<string?> ReadAsync(string key)
  {
    OnRead?.Invoke();
    return Task.FromResult(Values.GetValueOrDefault(key));
  }

  public Task WriteAsync(string key, string value)
  {
    if (!DropWrites)
    {
      Values[key] = value;
    }

    return Task.CompletedTask;
  }

  public void Remove(string key)
  {
    if (!IgnoreRemoval)
    {
      Values.Remove(key);
    }
  }
}

public sealed class MembershipRecoveryTests
{
  private static Harness Apple() => Harness.Created("native.memberships.purchase-intent.apple.default");

  private static MembershipVerificationSubmissionResult Verified() => new(
      MembershipVerificationKind.Replayed,
      MembershipFixture.Decode<NativeMembershipVerificationResponse>("native.memberships.verification-status.verified.default"));

  private static async Task InterruptAsync(Harness harness)
  {
    using var account = new CancellationTokenSource();
    harness.AccountLifetime = account.Token;
    harness.Store.AfterPurchase = account.Cancel;
    await Assert.ThrowsAsync<OperationCanceledException>(() =>
        harness.PurchaseAsync(harness.Empty, TestContext.Current.CancellationToken));
    harness.Store.AfterPurchase = null;
    harness.AccountLifetime = default;
  }

  [Fact]
  public async Task SignOutDuringPaymentKeepsOnlyTheOriginalAccountsRequestForRelaunch()
  {
    var harness = Apple();
    await InterruptAsync(harness);
    Assert.Empty(harness.Transport.VerificationBodies);
    var token = TestContext.Current.CancellationToken;
    var other = new MembershipEvidenceOutbox(harness.Storage, new Uri("https://voucha.test"), "other");
    var staging = new MembershipEvidenceOutbox(harness.Storage, new Uri("https://staging.test"), "member");
    Assert.Empty(await other.PendingAsync(token));
    Assert.Empty(await staging.PendingAsync(token));

    harness.Transport.Submissions.Enqueue(Verified());
    var outcome = Assert.Single(await harness.Session().RecoverAsync(token));
    Assert.False(outcome.SheetRequested);
    Assert.True(outcome.Replayed);
    Assert.Equal("verified", outcome.VerificationStatus);
    Assert.Equal(1, harness.Transport.MembershipCalls);
    Assert.Single(harness.Store.Launches);
    Assert.Equal(["idem-1"], harness.Keys.Issued);
    var posted = Assert.Single(harness.Transport.VerificationBodies);
    Assert.Equal("idem-1", posted.IdempotencyKey);
    Assert.Equal("apple_app_store", posted.Provider);
    Assert.Equal("00000000-0000-7000-8000-000000000803", posted.PurchaseIntentId);
    Assert.Equal("fixture-signed-transaction", posted.Evidence.GetProperty("signed_transaction").GetString());
    Assert.Empty(harness.Storage.Values);
    Assert.Empty(await harness.Session().RecoverAsync(token));
  }

  [Fact]
  public async Task AccountChangeWhileOpeningSnapshotPreventsSubmission()
  {
    var harness = Apple();
    await InterruptAsync(harness);
    using var account = new CancellationTokenSource();
    harness.AccountLifetime = account.Token;
    harness.Storage.OnRead = account.Cancel;
    await Assert.ThrowsAsync<OperationCanceledException>(() =>
        harness.Session().RecoverAsync(TestContext.Current.CancellationToken));
    Assert.Empty(harness.Transport.VerificationBodies);
    Assert.Single(harness.Storage.Values);
  }

  [Fact]
  public async Task LostWriteDoesNotPost()
  {
    var harness = Apple();
    harness.Storage.DropWrites = true;
    await Assert.ThrowsAsync<IOException>(() =>
        harness.PurchaseAsync(harness.Empty, TestContext.Current.CancellationToken));
    Assert.Empty(harness.Transport.VerificationBodies);
  }

  [Fact]
  public async Task LostRemovalReplaysTheIdenticalRequest()
  {
    var harness = Apple();
    harness.Storage.IgnoreRemoval = true;
    harness.Transport.Submissions.Enqueue(Verified());
    harness.Transport.Submissions.Enqueue(Verified());
    var token = TestContext.Current.CancellationToken;
    await Assert.ThrowsAsync<IOException>(() => harness.PurchaseAsync(harness.Empty, token));
    harness.Storage.IgnoreRemoval = false;
    Assert.Single(await harness.Session().RecoverAsync(token));
    var bodies = harness.Transport.VerificationBodies;
    Assert.Equal(2, bodies.Count);
    Assert.Equal(JsonSerializer.Serialize(bodies[0]), JsonSerializer.Serialize(bodies[1]));
    Assert.Empty(harness.Storage.Values);
  }

  [Fact]
  public async Task EachAcknowledgementRemovesOnlyItsOwnRecord()
  {
    var harness = Apple();
    await InterruptAsync(harness);
    await InterruptAsync(harness);
    harness.Transport.Submissions.Enqueue(Verified());
    var verified = Verified().Verification.Verification;
    harness.Transport.Submissions.Enqueue(new(MembershipVerificationKind.Created,
        new(verified with { Provider = "microsoft_store" })));
    var token = TestContext.Current.CancellationToken;
    await Assert.ThrowsAsync<InvalidDataException>(() => harness.Session().RecoverAsync(token));
    Assert.Equal("idem-2", Assert.Single(await harness.Outbox.PendingAsync(token)).IdempotencyKey);
    Assert.Equal(1, harness.Transport.MembershipCalls);
  }

  [Theory]
  [InlineData("null")]
  [InlineData("[{}]")]
  public async Task InvalidStorageCannotBecomeAnEmptyQueue(string value)
  {
    var harness = Apple();
    await InterruptAsync(harness);
    var key = Assert.Single(harness.Storage.Values).Key;
    harness.Storage.Values[key] = value;
    await Assert.ThrowsAsync<InvalidDataException>(() =>
        harness.Session().RecoverAsync(TestContext.Current.CancellationToken));
    Assert.Empty(harness.Transport.VerificationBodies);
    Assert.Equal(value, harness.Storage.Values[key]);
  }

  [Fact]
  public async Task UnrelatedIntentDoesNotOpenTheStore()
  {
    var harness = Apple();
    var products = MembershipFixture.Decode<MembershipPlansResponse>("native.memberships.plans.default").Products;
    var product = harness.Transport.IntentProductId;
    var intent = harness.Transport.Intent.Created!.PurchaseIntent with { ProductId = "unrelated" };
    var transport = new ScriptedTransport(harness.Transport.Intent with { Created = new(intent) });
    var token = TestContext.Current.CancellationToken;
    var session = new MembershipPurchaseSession(
        transport, harness.Store, harness.Outbox, harness.Keys, harness.Clock, token);
    await Assert.ThrowsAsync<InvalidDataException>(() => session.PurchaseAsync(
        product, "apple_app_store", NativeMembershipStore.AppleIos, products, harness.Empty, token));
    Assert.Empty(harness.Store.Launches);
    Assert.Empty(harness.Storage.Values);
  }

  [Fact]
  public async Task InterruptedPostIsReplayedWithTheSameBodyAfterReopening()
  {
    var harness = Apple();
    var token = TestContext.Current.CancellationToken;
    harness.Transport.SubmitError = new OperationCanceledException();
    await Assert.ThrowsAsync<OperationCanceledException>(() => harness.PurchaseAsync(harness.Empty, token));
    var original = Assert.Single(harness.Transport.VerificationBodies);
    harness.Transport.Submissions.Enqueue(Verified());
    Assert.Single(await harness.Session().RecoverAsync(token));
    Assert.Equal(JsonSerializer.Serialize(original), JsonSerializer.Serialize(harness.Transport.VerificationBodies[1]));
    Assert.Empty(harness.Storage.Values);
  }

  [Fact]
  public async Task AnotherVerificationCannotCompletePolling()
  {
    var harness = Apple();
    harness.Transport.Submissions.Enqueue(new(MembershipVerificationKind.Created,
        MembershipFixture.Decode<NativeMembershipVerificationResponse>("native.memberships.verification.pending.default")));
    harness.Transport.Statuses.Enqueue(Verified().Verification);
    await Assert.ThrowsAsync<InvalidDataException>(() =>
        harness.PurchaseAsync(harness.Empty, TestContext.Current.CancellationToken));
    Assert.Equal(0, harness.Transport.MembershipCalls);
    Assert.Empty(harness.Storage.Values);
  }
}
