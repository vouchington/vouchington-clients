using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Content;

public sealed class DeliveryReportTransportTests
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ThrottleDeadlineIsFixedAndClearedOnRetry(bool absolute)
  {
    var clock = new ConfirmationClock();
    var now = clock.GetUtcNow();
    var target = new DeliveryReports(new ConfirmationSessionStore(), clock).For(new("delivery", "sender", "preview"))!;
    var deadline = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds() + 131);
    using var refused = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
    refused.Headers.RetryAfter = absolute ? new(deadline) : new(TimeSpan.FromSeconds(131));
    using var http = new HttpClient(new RefuseOnce(refused)) { BaseAddress = new("https://api.test") };
    var api = new VouchaApiClient(http);
    var token = TestContext.Current.CancellationToken;
    Assert.False(await target.SubmitAsync(api, "spam", null, "proof", token));
    clock.Jump(TimeSpan.FromSeconds(10));
    Assert.Equal(UiMessageKey.SharedRateLimitRetryLater, target.FailureKey);
    Assert.Equal(absolute ? deadline : now.AddSeconds(131), target.RetryAt);
    Assert.True(await target.SubmitAsync(api, "spam", null, "fresh", token));
    Assert.Null(target.RetryAt);
    Assert.Null(target.FailureKey);
  }

  [Fact]
  public async Task DroppedResponseAfterHeadersProducesRetryableGuidance()
  {
    var target = new DeliveryReports(new ConfirmationSessionStore()).For(new("delivery", "sender", "preview"))!;
    using var refused = new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StreamContent(new BrokenBody()) };
    using var http = new HttpClient(new RefuseOnce(refused)) { BaseAddress = new("https://api.test") };
    var api = new VouchaApiClient(http);
    var token = TestContext.Current.CancellationToken;
    Assert.False(await target.SubmitAsync(api, "spam", null, "proof", token));
    Assert.Equal(UiMessageKey.ExtractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233, target.FailureKey);
    Assert.True(target.CanSubmit);
    Assert.True(await target.SubmitAsync(api, "spam", null, "fresh", token));
  }

  private sealed class BrokenBody : MemoryStream
  {
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        ValueTask.FromException<int>(new IOException("private connection details"));
  }

  private sealed class RefuseOnce(HttpResponseMessage refusal) : HttpMessageHandler
  {
    private int requests;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(++requests == 1 ? refusal : new HttpResponseMessage(HttpStatusCode.NoContent));
  }
}
