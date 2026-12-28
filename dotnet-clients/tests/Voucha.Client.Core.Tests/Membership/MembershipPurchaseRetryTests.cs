using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.NativeBilling;
using Xunit;

namespace Voucha.Client.Core.Tests.NativeBilling;

public sealed class MembershipPurchaseRetryTests
{
  private static Harness Ready()
  {
    var harness = Harness.Created("native.memberships.purchase-intent.apple.default");
    harness.Transport.Submissions.Enqueue(new MembershipVerificationSubmissionResult(
        MembershipVerificationKind.Created,
        MembershipFixture.Decode<NativeMembershipVerificationResponse>("native.memberships.verification-status.verified.default")));
    return harness;
  }

  private static Task<MembershipPurchaseOutcome> Buy(Harness harness, MembershipPurchaseSession session) =>
      harness.PurchaseAsync(harness.Empty, NativeMembershipStore.AppleIos, TestContext.Current.CancellationToken, session);

  [Fact]
  public async Task ASecondIntentOutageKeepsTheKeyUntilAnExplicitSameSessionRetry()
  {
    var harness = Ready();
    var session = harness.Session();
    harness.Transport.IntentErrors.Enqueue(new HttpRequestException("offline"));
    harness.Transport.IntentErrors.Enqueue(new VouchaApiException(HttpStatusCode.BadGateway, null));
    await Assert.ThrowsAsync<VouchaApiException>(() => Buy(harness, session));
    Assert.Empty(harness.Store.Launches);

    var outcome = await Buy(harness, session);
    Assert.Equal("idem-1", outcome.IdempotencyKey);
    Assert.Equal(["idem-1", "idem-1", "idem-1"], harness.Transport.IntentBodies.Select(body => body.IdempotencyKey));
    Assert.Equal("idem-1", Assert.Single(harness.Transport.VerificationBodies).IdempotencyKey);
    Assert.Single(harness.Store.Launches);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task FailedRequestsDoNotRepeatPermanentOrMalformedResponses(bool paid)
  {
    Exception[] failures =
    [
      new VouchaApiException(HttpStatusCode.Forbidden, null),
      new VouchaApiException(HttpStatusCode.TooManyRequests, null, TimeSpan.FromSeconds(20)),
      new VouchaApiDecodeException(HttpStatusCode.Created, "malformed"),
      new HttpRequestException(HttpRequestError.SecureConnectionError),
      new HttpIOException(HttpRequestError.InvalidResponse),
      new InvalidOperationException("not a transport outage"),
      new OperationCanceledException(),
    ];
    foreach (var failure in failures)
    {
      var harness = Ready();
      var session = harness.Session();
      if (paid) harness.Transport.SubmitError = failure;
      else harness.Transport.IntentErrors.Enqueue(failure);

      Assert.Same(failure, await Record.ExceptionAsync(() => Buy(harness, session)));
      Assert.Single(harness.Transport.IntentBodies);
      if (paid)
      {
        Assert.Single(harness.Transport.VerificationBodies);
        var evidence = Assert.Single(await harness.Outbox.PendingAsync(TestContext.Current.CancellationToken));
        Assert.Equal("idem-1", evidence.IdempotencyKey);
      }
      else
      {
        Assert.Empty(harness.Store.Launches);
        Assert.Equal("idem-2", (await Buy(harness, session)).IdempotencyKey);
      }
    }
  }

  [Fact]
  public async Task InterruptedResponseStreamsRetryWithoutChangingThePurchaseKey()
  {
    var harness = Ready();
    var session = harness.Session();
    harness.Transport.IntentErrors.Enqueue(new HttpIOException(HttpRequestError.ResponseEnded));
    harness.Transport.IntentErrors.Enqueue(new HttpIOException(HttpRequestError.ConnectionError));
    await Assert.ThrowsAsync<HttpIOException>(() => Buy(harness, session));
    Assert.Empty(harness.Store.Launches);
    Assert.Equal(2, harness.Transport.IntentBodies.Count);

    harness.Transport.SubmitError = new HttpIOException(HttpRequestError.ResponseEnded);
    Assert.Equal("idem-1", (await Buy(harness, session)).IdempotencyKey);
    Assert.Equal(["idem-1", "idem-1"], harness.Transport.VerificationBodies.Select(body => body.IdempotencyKey));
    Assert.Single(harness.Store.Launches);
  }

  [Fact]
  public async Task UnpaidStoreFailureKeepsTheKeyForOneExplicitRetryOnly()
  {
    var harness = Ready();
    var session = harness.Session();
    harness.Store.Launch = () => throw new MembershipStoreUnavailableException();
    await Assert.ThrowsAsync<MembershipStoreUnavailableException>(() => Buy(harness, session));
    Assert.Single(harness.Store.Launches);
    Assert.Empty(await harness.Outbox.PendingAsync(TestContext.Current.CancellationToken));

    harness.Store.Launch = null;
    Assert.Equal("idem-1", (await Buy(harness, session)).IdempotencyKey);
    Assert.Equal(2, harness.Store.Launches.Count);
    harness.Transport.Submissions.Enqueue(new MembershipVerificationSubmissionResult(
        MembershipVerificationKind.Created,
        MembershipFixture.Decode<NativeMembershipVerificationResponse>("native.memberships.verification-status.verified.default")));
    Assert.Equal("idem-2", (await Buy(harness, session)).IdempotencyKey);
  }

  [Fact]
  public async Task AmbiguousStoreFailureCancellationAndSessionChangeCannotResumeTheAttempt()
  {
    Exception[] failures =
    [
      new HttpRequestException("unknown outcome"),
      new OperationCanceledException(),
      new MembershipStoreUnavailableException("unpaid"),
    ];
    foreach (var failure in failures)
    {
      var harness = Ready();
      var session = harness.Session();
      harness.Store.Launch = () => throw failure;
      Assert.Same(failure, await Record.ExceptionAsync(() => Buy(harness, session)));
      harness.Store.Launch = null;
      if (failure is MembershipStoreUnavailableException) session = harness.Session();
      Assert.Equal("idem-2", (await Buy(harness, session)).IdempotencyKey);
    }
  }

  [Fact]
  public async Task EarlierOutageCannotReviveAKeyAfterALaterExplicitPurchase()
  {
    var harness = Ready();
    var session = harness.Session();
    var first = new TaskCompletionSource<MembershipStorePurchase>(TaskCreationOptions.RunContinuationsAsynchronously);
    harness.Store.Launch = () => first.Task;
    var pending = Buy(harness, session);
    Assert.Single(harness.Store.Launches);
    harness.Store.Launch = null;
    Assert.Equal("idem-2", (await Buy(harness, session)).IdempotencyKey);
    first.SetException(new MembershipStoreUnavailableException());
    await Assert.ThrowsAsync<MembershipStoreUnavailableException>(() => pending);

    harness.Store.Launch = () => throw new OperationCanceledException();
    await Assert.ThrowsAsync<OperationCanceledException>(() => Buy(harness, session));
    Assert.Equal("idem-3", harness.Transport.IntentBodies.Last().IdempotencyKey);
  }

  [Fact]
  public async Task ServerBackoffStopsImmediateRetryButKeepsTheUnpaidKey()
  {
    var harness = Ready();
    var session = harness.Session();
    harness.Transport.IntentErrors.Enqueue(new VouchaApiException(
        HttpStatusCode.ServiceUnavailable, null, TimeSpan.FromSeconds(30)));
    await Assert.ThrowsAsync<VouchaApiException>(() => Buy(harness, session));
    Assert.Single(harness.Transport.IntentBodies);
    Assert.Equal("idem-1", (await Buy(harness, session)).IdempotencyKey);
  }

  [Fact]
  public async Task OnlyTimeoutAndTransientHttpFailuresReplayTheSameBodyOnce()
  {
    var harness = Ready();
    harness.Transport.IntentErrors.Enqueue(new TaskCanceledException("timeout", new TimeoutException()));
    harness.Transport.SubmitError = new VouchaApiException(HttpStatusCode.ServiceUnavailable, null);
    var outcome = await Buy(harness, harness.Session());
    Assert.Equal("verified", outcome.VerificationStatus);
    Assert.Equal(2, harness.Transport.IntentBodies.Count);
    Assert.Same(harness.Transport.IntentBodies[0], harness.Transport.IntentBodies[1]);
    Assert.Equal(2, harness.Transport.VerificationBodies.Count);
    Assert.Same(harness.Transport.VerificationBodies[0], harness.Transport.VerificationBodies[1]);
    Assert.Single(harness.Store.Launches);
  }
}
