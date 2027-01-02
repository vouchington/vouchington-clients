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
    var outcome = await Assert.Single(await harness.Session().RecoverAsync(token)).Completion;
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
    Assert.Equal("fixture-signed-transaction", posted.Evidence.GetProperty("signed_transaction_info").GetString());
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
    await Assert.Single(await harness.Session().RecoverAsync(token)).Completion;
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
    var recovered = await harness.Session().RecoverAsync(token);
    Assert.Equal("verified", (await recovered[0].Completion).VerificationStatus);
    await Assert.ThrowsAsync<InvalidDataException>(() => recovered[1].Completion);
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
    await Assert.Single(await harness.Session().RecoverAsync(token)).Completion;
    Assert.Equal(JsonSerializer.Serialize(original), JsonSerializer.Serialize(harness.Transport.VerificationBodies[1]));
    Assert.Empty(harness.Storage.Values);
  }

  [Fact]
  public async Task AcceptedVerificationResumesFromCurrentMembershipWithoutPaymentOrResubmission()
  {
    var harness = Apple();
    var token = TestContext.Current.CancellationToken;
    var session = harness.Session();
    var verified = Verified().Verification;
    var id = verified.Verification.Id;
    Assert.Null(await session.ResumePendingAsync(id, token));
    var overview = harness.Empty;
    var pending = new NativeMembershipPendingVerification(id, "apple_app_store", null, "pending");
    harness.Transport.Overviews.Enqueue(overview with
    {
      Pending = overview.Pending with { Verifications = [pending, pending with { Id = "done", Status = "verified" }] },
    });
    Assert.Null(await session.ResumePendingAsync("done", token));
    harness.Transport.Statuses.Enqueue(verified);
    Assert.Equal(verified.Verification, await session.ResumePendingAsync(id, token));
    Assert.Equal(4, harness.Transport.MembershipCalls);
    Assert.Empty(harness.Transport.VerificationBodies);
    Assert.Empty(harness.Store.Launches);
    Assert.Empty(harness.Keys.Issued);
  }

  [Fact]
  public async Task PendingStatusDoesNotDelayAnotherUnsentSubmission()
  {
    var harness = Apple();
    await InterruptAsync(harness);
    await InterruptAsync(harness);
    var pending = MembershipFixture.Decode<NativeMembershipVerificationResponse>("native.memberships.verification.pending.default");
    harness.Transport.Submissions.Enqueue(new(MembershipVerificationKind.Created, pending));
    harness.Transport.Submissions.Enqueue(Verified());
    harness.Transport.OnVerification = () => Assert.Empty(harness.Storage.Values);
    harness.Transport.Statuses.Enqueue(new(Verified().Verification.Verification with { Id = pending.Verification.Id }));
    var recovered = await harness.Session().RecoverAsync(TestContext.Current.CancellationToken);
    var results = await Task.WhenAll(recovered.Select(item => item.Completion));
    Assert.Equal(["idem-1", "idem-2"], results.Select(result => result.IdempotencyKey));
    Assert.All(results, result => Assert.Equal("verified", result.VerificationStatus));
    Assert.Equal(2, harness.Transport.VerificationBodies.Count);
  }

  [Fact]
  public async Task LaterSubmissionFailureStillFinishesAnEarlierPendingVerification()
  {
    var harness = Apple();
    await InterruptAsync(harness);
    await InterruptAsync(harness);
    var pending = MembershipFixture.Decode<NativeMembershipVerificationResponse>("native.memberships.verification.pending.default");
    harness.Transport.Submissions.Enqueue(new(MembershipVerificationKind.Created, pending));
    harness.Transport.Statuses.Enqueue(new(Verified().Verification.Verification with { Id = pending.Verification.Id }));
    harness.Transport.OfflineKey = "idem-2";
    var token = TestContext.Current.CancellationToken;
    var recovered = await harness.Session().RecoverAsync(token);
    await Assert.ThrowsAsync<HttpRequestException>(() => recovered[1].Completion);
    Assert.Equal("verified", (await recovered[0].Completion).VerificationStatus);
    Assert.Equal(["idem-1", "idem-2", "idem-2"], harness.Transport.VerificationBodies.Select(body => body.IdempotencyKey));
    Assert.Equal("idem-2", Assert.Single(await harness.Outbox.PendingAsync(token)).IdempotencyKey);
    Assert.Empty(harness.Transport.Statuses);
    Assert.Equal(1, harness.Transport.MembershipCalls);
  }

  [Fact]
  public async Task SubmissionErrorIsObservableWhileAnotherVerificationWaitsForTheAccount()
  {
    var harness = Apple();
    await InterruptAsync(harness);
    await InterruptAsync(harness);
    var pending = MembershipFixture.Decode<NativeMembershipVerificationResponse>("native.memberships.verification.pending.default");
    harness.Transport.Submissions.Enqueue(new(MembershipVerificationKind.Created, pending));
    harness.Transport.Statuses.Enqueue(pending);
    harness.Transport.OfflineKey = "idem-2";
    using var account = new CancellationTokenSource();
    harness.AccountLifetime = account.Token;
    harness.Clock.HoldNext = token => Task.Delay(Timeout.InfiniteTimeSpan, token);
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    timeout.CancelAfter(TimeSpan.FromSeconds(10));
    var recovered = await harness.Session().RecoverAsync(timeout.Token);
    Assert.Equal(["idem-1", "idem-2"], recovered.Select(item => item.IdempotencyKey));
    await Assert.ThrowsAsync<HttpRequestException>(() => recovered[1].Completion);
    Assert.False(recovered[0].Completion.IsCompleted);
    account.Cancel();
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recovered[0].Completion);
    Assert.Equal("idem-2", Assert.Single(await harness.Outbox.PendingAsync(timeout.Token)).IdempotencyKey);
    Assert.Equal(0, harness.Transport.MembershipCalls);
  }

  [Fact]
  public async Task AnotherPendingVerificationCanFinishWhileTheFirstIsAsleep()
  {
    var harness = Apple();
    await InterruptAsync(harness);
    await InterruptAsync(harness);
    var first = MembershipFixture.Decode<NativeMembershipVerificationResponse>("native.memberships.verification.pending.default");
    var second = Verified().Verification;
    harness.Transport.Submissions.Enqueue(new(MembershipVerificationKind.Created, first));
    harness.Transport.Submissions.Enqueue(new(MembershipVerificationKind.Created,
        new(second.Verification with { Status = "pending" })));
    harness.Transport.Statuses.Enqueue(first);
    harness.Transport.Statuses.Enqueue(second);
    harness.Transport.Statuses.Enqueue(new(second.Verification with { Id = first.Verification.Id }));
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    harness.Clock.HoldNext = token => release.Task.WaitAsync(token);
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    timeout.CancelAfter(TimeSpan.FromSeconds(10));
    var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    harness.Transport.OnMembership = () => refreshed.TrySetResult();
    var recovery = await harness.Session().RecoverAsync(timeout.Token);
    try
    {
      await refreshed.Task.WaitAsync(timeout.Token);
      Assert.False(recovery[0].Completion.IsCompleted);
      Assert.Equal("verified", (await recovery[1].Completion).VerificationStatus);
      Assert.Equal(1, harness.Transport.MembershipCalls);
    }
    finally
    {
      release.SetResult();
    }

    var results = await Task.WhenAll(recovery.Select(item => item.Completion));
    Assert.Equal(["idem-1", "idem-2"], results.Select(result => result.IdempotencyKey));
    Assert.All(results, result => Assert.Equal("verified", result.VerificationStatus));
    Assert.Equal(2, harness.Transport.MembershipCalls);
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
