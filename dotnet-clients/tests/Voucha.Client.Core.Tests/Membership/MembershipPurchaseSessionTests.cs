using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.NativeBilling;
using Xunit;

namespace Voucha.Client.Core.Tests.NativeBilling;

public sealed class MembershipPurchaseSessionTests
{
  [Fact]
  public async Task ConflictDoesNotOpenASheetOrPortal()
  {
    var conflict = MembershipFixture.Decode<NativeMembershipPurchaseConflict>(
        "native.memberships.purchase-intent.conflict.default");
    var harness = Harness.For(new MembershipIntentSubmission(MembershipIntentKind.Conflict, null, conflict));
    var outcome = await harness.PurchaseAsync(harness.Empty, TestContext.Current.CancellationToken);

    Assert.False(outcome.SheetRequested);
    Assert.Equal(MembershipPurchaseRefusal.Conflict, outcome.Refusal);
    Assert.Equal("2027-01-01T00:00:00.000Z", outcome.EligibleAt);
    Assert.Equal("billing_portal", outcome.ManagementDestination);
    Assert.Empty(harness.Store.Launches);
    Assert.DoesNotContain("http", outcome.ManagementDestination, StringComparison.Ordinal);
  }

  [Fact]
  public async Task AdmittedApplePurchasePostsFixtureEvidenceAndRemovesTheOutbox()
  {
    var harness = Harness.Created("native.memberships.purchase-intent.apple.default");
    harness.Transport.Submissions.Enqueue(Created("native.memberships.verification.pending.default"));
    harness.Transport.Statuses.Enqueue(VerifiedAfterPending());
    var outcome = await harness.PurchaseAsync(harness.Empty, TestContext.Current.CancellationToken);

    Assert.True(outcome.SheetRequested);
    Assert.Equal("verified", outcome.VerificationStatus);
    Assert.False(outcome.Replayed);
    var launch = Assert.Single(harness.Store.Launches);
    Assert.Equal(["idem-1"], harness.Keys.Issued);
    var body = Assert.Single(harness.Transport.VerificationBodies);
    Assert.Equal("idem-1", body.IdempotencyKey);
    Assert.Equal("00000000-0000-7000-8000-000000000803", body.PurchaseIntentId);
    Assert.Equal("apple_app_store", body.Provider);
    Assert.Equal("fixture-signed-transaction", body.Evidence.GetProperty("signed_transaction_info").GetString());
    Assert.Equal("00000000-0000-7000-8000-000000000803", launch.GetProperty("app_account_token").GetString());
    Assert.Empty(await harness.Outbox.PendingAsync(TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task StripeAndMismatchedLaunchesDoNotOpenBilling()
  {
    (string Name, NativeMembershipStore Surface, string Field)[] cases =
    [
      ("native.memberships.purchase-intent.stripe.default", NativeMembershipStore.AppleIos, "unused"),
      ("native.memberships.purchase-intent.google.default", NativeMembershipStore.GooglePlay, "voucha.plus.monthly"),
      ("native.memberships.purchase-intent.google.default", NativeMembershipStore.GooglePlay, "offer_id"),
      ("native.memberships.purchase-intent.microsoft.default", NativeMembershipStore.MicrosoftStore, "9NBLGGH4V0Q1"),
      ("native.memberships.purchase-intent.microsoft.default", NativeMembershipStore.MicrosoftStore, "0010"),
    ];
    foreach (var (name, surface, field) in cases)
    {
      var json = MembershipFixture.Json(name).Replace(field, "other", StringComparison.Ordinal);
      var response = JsonSerializer.Deserialize<NativeMembershipPurchaseIntentResponse>(json, VouchaApiJson.Options);
      var harness = Harness.For(new MembershipIntentSubmission(MembershipIntentKind.Created, response, null));
      var outcome = await harness.PurchaseAsync(harness.Empty, surface, TestContext.Current.CancellationToken);
      Assert.False(outcome.SheetRequested);
      Assert.NotNull(outcome.Refusal);
      Assert.Empty(harness.Store.Launches);
    }
  }

  [Fact]
  public async Task ReplacementReplayAndRetryReuseTheAttemptKey()
  {
    var lifecycle = MembershipFixture.Decode<NativeMembershipOverview>("native.memberships.me.lifecycle.default");
    var blocked = Harness.Created("native.memberships.purchase-intent.apple.default");
    var blockedOutcome = await blocked.PurchaseAsync(lifecycle, TestContext.Current.CancellationToken);
    Assert.Equal(MembershipPurchaseRefusal.ReplacementUnavailable, blockedOutcome.Refusal);
    Assert.Empty(blocked.Store.Launches);

    var replay = Harness.Created("native.memberships.purchase-intent.apple.default");
    replay.Transport.Submissions.Enqueue(Replayed("native.memberships.verification-status.verified.default"));
    var replayed = await replay.PurchaseAsync(replay.Empty, TestContext.Current.CancellationToken);
    Assert.True(replayed.Replayed);
    Assert.Equal("verified", replayed.VerificationStatus);
    Assert.Empty(await replay.Outbox.PendingAsync(TestContext.Current.CancellationToken));

    var retried = Harness.Created("native.memberships.purchase-intent.apple.default");
    retried.Transport.SubmitError = new HttpRequestException("offline");
    retried.Transport.Submissions.Enqueue(Created("native.memberships.verification-status.verified.default"));
    var retriedOutcome = await retried.PurchaseAsync(retried.Empty, TestContext.Current.CancellationToken);
    Assert.Equal(["idem-1", "idem-1"], retried.Transport.VerificationBodies.Select(body => body.IdempotencyKey));
    Assert.Equal("verified", retriedOutcome.VerificationStatus);
    Assert.Empty(await retried.Outbox.PendingAsync(TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task ANewPurchaseUsesANewIdempotencyKey()
  {
    var harness = Harness.Created("native.memberships.purchase-intent.apple.default");
    harness.Transport.Submissions.Enqueue(Created("native.memberships.verification-status.verified.default"));
    harness.Transport.Submissions.Enqueue(Created("native.memberships.verification-status.verified.default"));
    await harness.PurchaseAsync(harness.Empty, TestContext.Current.CancellationToken);
    await harness.PurchaseAsync(harness.Empty, TestContext.Current.CancellationToken);
    Assert.Equal(["idem-1", "idem-2"], harness.Keys.Issued);
  }

  [Fact]
  public async Task PollingWaitsForProcessingTimeBackoffAndForegroundRefresh()
  {
    var pending = Verification("native.memberships.verification-status.pending.default");
    var verified = VerifiedAfterPending();
    var harness = Harness.Created("native.memberships.purchase-intent.apple.default");
    harness.Transport.Submissions.Enqueue(new MembershipVerificationSubmissionResult(
        MembershipVerificationKind.Created,
        pending));
    for (var index = 0; index < 5; index += 1)
    {
      harness.Transport.Statuses.Enqueue(pending);
    }

    harness.Transport.Statuses.Enqueue(verified);
    var outcome = await harness.PurchaseAsync(harness.Empty, TestContext.Current.CancellationToken);
    Assert.Equal(
        new[] { 1, 2, 4, 8, 15 }.Select(seconds => TimeSpan.FromSeconds(seconds)),
        harness.Clock.Sleeps);
    Assert.Equal("verified", outcome.VerificationStatus);

    var scheduled = Harness.Created("native.memberships.purchase-intent.apple.default");
    scheduled.Transport.Submissions.Enqueue(new MembershipVerificationSubmissionResult(
        MembershipVerificationKind.Created,
        pending));
    scheduled.Transport.Statuses.Enqueue(Pending("purchase_pending"));
    scheduled.Transport.Statuses.Enqueue(verified);
    await scheduled.PurchaseAsync(scheduled.Empty, TestContext.Current.CancellationToken);
    Assert.Equal([TimeSpan.FromSeconds(1)], scheduled.Clock.Sleeps);

    var foreground = Harness.Created("native.memberships.purchase-intent.apple.default");
    foreground.Transport.Submissions.Enqueue(new MembershipVerificationSubmissionResult(
        MembershipVerificationKind.Created,
        pending));
    foreground.Transport.Statuses.Enqueue(pending);
    foreground.Transport.Statuses.Enqueue(verified);
    foreground.Transport.OnVerification = foreground.Signals.NoteForeground;
    await foreground.PurchaseAsync(foreground.Empty, TestContext.Current.CancellationToken);
    Assert.Empty(foreground.Clock.Sleeps);
  }

  [Fact]
  public async Task DelayedVerificationKeepsPollingAtTheCappedInterval()
  {
    var harness = PendingHarness(10);
    var result = await harness.PurchaseAsync(harness.Empty, TestContext.Current.CancellationToken);
    Assert.Equal("verified", result.VerificationStatus);
    Assert.Equal(
        new[] { 1, 2, 4, 8, 15, 15, 15, 15, 15, 15 }.Select(seconds => TimeSpan.FromSeconds(seconds)),
        harness.Clock.Sleeps);
    Assert.Single(harness.Transport.VerificationBodies);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task UpdateInterruptsAnActiveDelayAndTheFollowingDelayStillRuns(bool foreground)
  {
    var harness = PendingHarness(2);
    var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var interrupted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    harness.Clock.HoldNext = async token =>
    {
      entered.SetResult();
      try
      {
        await Task.Delay(Timeout.InfiniteTimeSpan, token);
      }
      finally
      {
        interrupted.SetResult();
      }
    };

    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    timeout.CancelAfter(TimeSpan.FromSeconds(10));
    var purchase = harness.PurchaseAsync(harness.Empty, timeout.Token);
    await entered.Task.WaitAsync(timeout.Token);
    if (foreground)
    {
      harness.Signals.NoteForeground();
    }
    else
    {
      harness.Signals.NoteStoreUpdate();
    }

    Assert.Equal("verified", (await purchase).VerificationStatus);
    Assert.True(interrupted.Task.IsCompletedSuccessfully);
    Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)], harness.Clock.Sleeps);
    Assert.Single(harness.Transport.VerificationBodies);
  }

  [Fact]
  public async Task EndingTheAccountDuringADelayStopsAllFurtherReads()
  {
    var harness = PendingHarness(1);
    using var account = new CancellationTokenSource();
    harness.AccountLifetime = account.Token;
    harness.Clock.HoldNext = token =>
    {
      account.Cancel();
      return Task.FromCanceled(token);
    };
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
        harness.PurchaseAsync(harness.Empty, TestContext.Current.CancellationToken));
    Assert.Single(harness.Transport.Statuses);
    Assert.Equal(0, harness.Transport.MembershipCalls);
  }

  private static Harness PendingHarness(int count)
  {
    var pending = Verification("native.memberships.verification-status.pending.default");
    var harness = Harness.Created("native.memberships.purchase-intent.apple.default");
    harness.Transport.Submissions.Enqueue(new MembershipVerificationSubmissionResult(
        MembershipVerificationKind.Created, pending));
    for (var index = 0; index < count; index++)
    {
      harness.Transport.Statuses.Enqueue(pending);
    }

    harness.Transport.Statuses.Enqueue(VerifiedAfterPending());
    return harness;
  }

  [Fact]
  public async Task ReplayRefreshesMembershipAndPendingPollingSurvivesAFailedHint()
  {
    var replay = Harness.Created("native.memberships.purchase-intent.apple.default");
    replay.Transport.Submissions.Enqueue(Replayed("native.memberships.verification-status.verified.default"));
    var replayed = await replay.PurchaseAsync(replay.Empty, TestContext.Current.CancellationToken);
    Assert.True(replayed.Replayed);
    Assert.Equal(1, replay.Transport.MembershipCalls);

    var pending = Verification("native.memberships.verification-status.pending.default");
    var verified = VerifiedAfterPending();
    var interrupted = Harness.Created("native.memberships.purchase-intent.apple.default");
    interrupted.Transport.Submissions.Enqueue(new MembershipVerificationSubmissionResult(
        MembershipVerificationKind.Created,
        pending));
    interrupted.Transport.Statuses.Enqueue(pending);
    interrupted.Transport.Statuses.Enqueue(verified);
    interrupted.Transport.MembershipError = new InvalidOperationException("offline");
    var outcome = await interrupted.PurchaseAsync(interrupted.Empty, TestContext.Current.CancellationToken);
    Assert.Equal("verified", outcome.VerificationStatus);
    Assert.Equal([TimeSpan.FromSeconds(1)], interrupted.Clock.Sleeps);
  }

  [Fact]
  public async Task CancelledPurchaseKeepsPaidEvidence()
  {
    var harness = Harness.Created("native.memberships.purchase-intent.apple.default");
    harness.Transport.Submissions.Enqueue(Created("native.memberships.verification-status.verified.default"));
    using var cancellation = new CancellationTokenSource();
    harness.Store.AfterPurchase = cancellation.Cancel;
    harness.Transport.SubmitError = new OperationCanceledException();
    await Assert.ThrowsAsync<OperationCanceledException>(() =>
        harness.PurchaseAsync(harness.Empty, cancellation.Token));
    Assert.Equal("idem-1", Assert.Single(await harness.Outbox.PendingAsync(CancellationToken.None)).IdempotencyKey);
  }

  private static MembershipVerificationSubmissionResult Created(string name) =>
      new(MembershipVerificationKind.Created, Verification(name));

  private static MembershipVerificationSubmissionResult Replayed(string name) =>
      new(MembershipVerificationKind.Replayed, Verification(name));

  private static NativeMembershipVerificationResponse Verification(string name) =>
      MembershipFixture.Decode<NativeMembershipVerificationResponse>(name);

  private static NativeMembershipVerificationResponse VerifiedAfterPending()
  {
    // The standalone terminal fixture describes a different verification.
    var verified = Verification("native.memberships.verification-status.verified.default");
    var pending = Verification("native.memberships.verification-status.pending.default");
    return new(verified.Verification with { Id = pending.Verification.Id });
  }

  private static NativeMembershipVerificationResponse Pending(string reason)
  {
    var json = """
    {"verification":{"created_at":"2026-09-09T12:00:00.000Z","id":"00000000-0000-7000-8000-000000000807","provider":"apple_app_store","reason_code":"REASON","status":"pending"}}
    """.Replace("REASON", reason, StringComparison.Ordinal);
    return JsonSerializer.Deserialize<NativeMembershipVerificationResponse>(json, VouchaApiJson.Options)
        ?? throw new InvalidOperationException("Pending verification did not decode.");
  }
}
