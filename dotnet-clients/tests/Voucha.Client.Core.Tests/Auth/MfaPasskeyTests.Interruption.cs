using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Auth;

public sealed partial class MfaPasskeyTests
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task LeavingDuringRefreshClearsOnlyTheAttemptThatInstalledTheSession(bool replace)
  {
    using var handler = new RecordingHandler([Reply("options"), Reply("verified")]);
    using var http = new HttpClient(handler) { BaseAddress = Origin };
    var session = new PendingRefresh();
    using var model = Model(http, session, new Provider());
    model.TotpCode = "123456";
    var attempt = model.SignInWithPasskeyAsync(TestContext.Current.CancellationToken);
    await session.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
    model.CancelPasskeyMfa();
    if (replace) model.AcceptMfaChallenge("replacement");
    session.Release.SetResult();
    await attempt;
    Assert.True(model.IsAuthenticated);
    Assert.False(session.Cancelled);
    Assert.Equal(2, handler.Requests.Count);
    if (replace)
    {
      Assert.Equal(UiLocalization.English.Localize(UiMessageKey.NativeDotnetAuthMfaCodeRequired), model.StatusMessage);
      Assert.Equal("123456", model.TotpCode);
    }
    else
    {
      Assert.Empty(model.TotpCode);
      await model.VerifyTotpAsync(TestContext.Current.CancellationToken);
      Assert.Equal(UiLocalization.English.Localize(UiMessageKey.NativeDotnetAuthNoMfaChallenge), model.StatusMessage);
    }
  }

  [Theory]
  [InlineData(true, 408)]
  [InlineData(false, 408)]
  [InlineData(true, 429)]
  [InlineData(false, 429)]
  [InlineData(false, 503)]
  public async Task NetworkTimeoutAndRateLimitKeepTheChallengeForRetry(bool atOptions, int status)
  {
    using var handler = new InterruptedRequest(atOptions, status);
    using var http = new HttpClient(handler) { BaseAddress = Origin };
    var session = new AnonymousSessionStore();
    var clock = new Clock();
    using var model = new AuthViewModel(new AuthenticationService(new VouchaApiClient(http), session, new Provider()),
        session, timeProvider: clock);
    model.AcceptMfaChallenge(Attempt);
    await model.SignInWithPasskeyAsync(TestContext.Current.CancellationToken);
    var expected = status switch
    {
      429 => UiLocalization.English.Localize(UiMessageKey.SharedRateLimitRetryLater) + " " +
          clock.GetLocalNow().AddSeconds(75).ToString("G", UiLocalization.English.Culture),
      503 => UiLocalization.English.Localize(UiMessageKey.ExtractedCommunitiesPersonalEvalsUnavailable),
      _ => UiLocalization.English.Localize(UiMessageKey.ExtractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233),
    };
    Assert.Equal(expected, model.StatusMessage);
    await model.SignInWithPasskeyAsync(TestContext.Current.CancellationToken);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.SharedLoginAttemptExpired), model.StatusMessage);
    Assert.False(model.IsAuthenticated);
  }

  private sealed class Clock : TimeProvider
  {
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
  }

  private sealed class InterruptedRequest(bool atOptions, int status) : HttpMessageHandler
  {
    private int count;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      count++;
      if (count == 1 && !atOptions) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
      { Content = new StringContent(Reply("options").Body) });
      if (count > (atOptions ? 1 : 2))
      {
        Assert.EndsWith("/options", request.RequestUri?.AbsolutePath, StringComparison.Ordinal);
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        { Content = new StringContent(Reply("expired").Body) });
      }
      if (status == 408) throw new TaskCanceledException("timeout", new TimeoutException());
      var response = new HttpResponseMessage((HttpStatusCode)status);
      response.Headers.RetryAfter = new(TimeSpan.FromSeconds(75));
      return Task.FromResult(response);
    }
  }

  private sealed class PendingRefresh : ISessionStore
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool Cancelled { get; private set; }
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public SessionSnapshot Current { get; private set; } = new(null);
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
      Started.SetResult();
      await Release.Task;
      Cancelled = cancellationToken.IsCancellationRequested;
      Current = new(new User(Member, "alice"));
      SessionChanged?.Invoke(this, new(Current));
    }
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
