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
}
