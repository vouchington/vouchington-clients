using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.Core.Tests.Auth;

public sealed partial class MfaPasskeyTests
{
  [Theory]
  [InlineData("75", true)]
  [InlineData("Thu, 01 Jan 1970 00:01:15 GMT", true)]
  [InlineData("Wed, 31 Dec 1969 23:59:59 GMT", false)]
  [InlineData("0", false)]
  [InlineData("-5", false)]
  [InlineData("broken", false)]
  [InlineData("99999999999999999999999", false)]
  [InlineData(null, false)]
  public async Task CodeSubmissionUsesAFixedDeadlineAndRetainsTheAttempt(string? header, bool valid)
  {
    using var handler = new LimitedCode(header);
    using var http = new HttpClient(handler) { BaseAddress = Origin };
    var session = new AnonymousSessionStore();
    var clock = new MovingClock();
    using var model = new AuthViewModel(new AuthenticationService(new VouchaApiClient(http), session, new Provider()),
        session, timeProvider: clock);
    model.AcceptMfaChallenge(Attempt);
    model.TotpCode = "123456";
    await model.VerifyTotpAsync(TestContext.Current.CancellationToken);
    var guidance = UiLocalization.English.Localize(UiMessageKey.SharedRateLimitRetryLater);
    var expected = guidance + (valid ? " " + clock.GetLocalNow().AddSeconds(75).ToString("G", UiLocalization.English.Culture) : "");
    Assert.Equal(expected, model.StatusMessage);
    clock.Seconds = 42;
    Assert.Equal(expected, model.StatusMessage);
    Assert.Equal("123456", model.TotpCode);
    Assert.False(model.IsAuthenticated);
    Assert.Single(handler.Bodies);

    await model.VerifyTotpAsync(TestContext.Current.CancellationToken);
    Assert.Equal(guidance, model.StatusMessage);
    Assert.Equal(2, handler.Bodies.Count);
    Assert.All(handler.Bodies, body => Assert.Contains(Attempt, body, StringComparison.Ordinal));
  }

  private sealed class MovingClock : TimeProvider
  {
    public int Seconds { get; set; }
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddSeconds(Seconds);
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
  }

  private sealed class LimitedCode(string? header) : HttpMessageHandler
  {
    public List<string> Bodies { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Assert.Equal("/api/v1/auth/mfa/totp/verification", request.RequestUri?.AbsolutePath);
      Bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
      var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
      { Content = new StringContent("""{"code":"LOGIN_ATTEMPT_EXPIRED","message":"internal"}""") };
      if (header is not null && Bodies.Count == 1) response.Headers.TryAddWithoutValidation("Retry-After", header);
      return response;
    }
  }
}
