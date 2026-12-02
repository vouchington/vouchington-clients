using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Xunit;

namespace Voucha.Client.Core.Tests.Auth;

public sealed partial class SessionRecoveryTests
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task UnauthorizedDecisionUsesCredentialsActuallyDispatchedAfterWaiting(bool waitingReplay)
  {
    using var fixture = new RecoveryFixture();
    await fixture.SeedAsync();
    var gate = new ReviewDispatchGate(waitingReplay ? 2 : 1,
        new SessionCookiePersistenceHandler(fixture.Jar, fixture.Terminal));
    using var http = new HttpClient(new ClientMetadataHandler(new(ClientPlatform.Windows, "1.0"), Origin,
        fixture.Jar, gate))
    { BaseAddress = Origin };
    var api = new VouchaApiClient(http);
    fixture.Terminal.Renew = async request =>
    {
      var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(TestContext.Current.CancellationToken));
      return body.RootElement.GetProperty("dt").GetString() == "old-dt"
          ? Rotated() : Rotated(dt: "second-dt", st: "second-st");
    };
    fixture.Terminal.Other = request =>
    {
      if (request.RequestUri!.AbsolutePath == "/api/v1/my/identity")
        return Task.FromResult(Json(HttpStatusCode.OK, new { identity = new { id = "user-1" } }));
      var fresh = request.Headers.GetValues("Cookie").Single().Contains("st=second-st", StringComparison.Ordinal);
      return Task.FromResult(Json(!waitingReplay && fresh ? HttpStatusCode.OK : HttpStatusCode.Unauthorized,
          new { code = "AUTH_REQUIRED" }));
    };
    var call = api.SendAsync(new ApiRequest(HttpMethod.Get, "/api/v1/posts"), TestContext.Current.CancellationToken);
    try
    {
      await Task.WhenAny(gate.Entered.Task, call).WaitAsync(TestContext.Current.CancellationToken);
      if (call.IsCompleted) await call;
      await gate.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);
      await ((IForcedSessionRefreshStore)fixture.Store).RefreshAsync(true, TestContext.Current.CancellationToken);
    }
    finally { gate.Release.TrySetResult(); }
    if (waitingReplay)
    {
      await Assert.ThrowsAsync<VouchaApiException>(() => call);
      Assert.False(fixture.Jar.HasDeviceCookie);
      Assert.False(fixture.Store.Current.IsAuthenticated);
      Assert.Null(fixture.Persistence.Value);
    }
    else
    {
      await call;
      Assert.Equal("second-st", fixture.Jar.CookieContainer.GetCookies(Origin)["st"]!.Value);
      Assert.Contains("second-st", fixture.Persistence.Value!);
    }
    Assert.Equal(2, fixture.Terminal.RenewCount);
  }

  [Fact]
  public async Task TransportWithoutCookieDispatchSnapshotDoesNotInventRecoveryState()
  {
    using var fixture = new RecoveryFixture();
    await fixture.SeedAsync();
    fixture.Terminal.Other = _ => Task.FromResult(Json(HttpStatusCode.Unauthorized, new { code = "AUTH_REQUIRED" }));
    using var http = new HttpClient(new ClientMetadataHandler(new(ClientPlatform.Windows, "1.0"), Origin,
        fixture.Jar, fixture.Terminal))
    { BaseAddress = Origin };
    var api = new VouchaApiClient(http);
    var error = await Assert.ThrowsAsync<VouchaApiException>(() => api.SendAsync(
        new ApiRequest(HttpMethod.Get, "/api/v1/posts"), TestContext.Current.CancellationToken));
    Assert.Equal("AUTH_REQUIRED", error.ErrorCode);
    Assert.Equal(0, fixture.Terminal.RenewCount);
    Assert.Contains("old-st", fixture.Persistence.Value!);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task MintRecoveryCannotRotateOrReplayUsingReplacementCookies(bool pauseReplay)
  {
    const string mintPath = "/api/v1/oauth/native-session-tokens";
    var cancellationToken = TestContext.Current.CancellationToken;
    using var fixture = new RecoveryFixture();
    await fixture.SeedAsync();
    var gate = new ReviewDispatchGate(pauseReplay ? 2 : 1,
        new SessionCookiePersistenceHandler(fixture.Jar, fixture.Terminal),
        pauseReplay ? mintPath : "/api/v1/session");
    using var http = new HttpClient(new ClientMetadataHandler(
        new(ClientPlatform.Windows, "1.0"), Origin, fixture.Jar, gate))
    { BaseAddress = Origin };
    var mintRequests = 0;
    fixture.Terminal.Other = _ =>
    {
      Interlocked.Increment(ref mintRequests);
      return Task.FromResult(Json(HttpStatusCode.Unauthorized, new { code = "AUTH_REQUIRED" }));
    };
    var mint = new VouchaApiClient(http).MintNativeSessionMcpTokenAsync(
        "windows", fixture.Jar.NativeSessionEpoch, cancellationToken);
    try
    {
      await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
      await fixture.Jar.StoreSessionTokensAsync(
          "replacement-dt", "replacement-st", TimeSpan.FromHours(1), TimeSpan.FromHours(1), cancellationToken);
    }
    finally { gate.Release.TrySetResult(); }

    await Assert.ThrowsAsync<UnauthorizedAccessException>(() => mint);
    Assert.Equal(pauseReplay ? 1 : 0, fixture.Terminal.RenewCount);
    Assert.Equal(1, mintRequests);
    Assert.Equal("replacement-st", fixture.Jar.CookieContainer.GetCookies(Origin)["st"]?.Value);
  }

  [Fact]
  public async Task RecoveryForASupersededNativeSessionCannotRenewReplacementCookies()
  {
    var cancellationToken = TestContext.Current.CancellationToken;
    using var fixture = new RecoveryFixture();
    await fixture.SeedAsync();
    var previousEpoch = fixture.Jar.NativeSessionEpoch;
    await fixture.Jar.StoreSessionTokensAsync(
        "replacement-dt", "replacement-st", TimeSpan.FromHours(1), TimeSpan.FromHours(1), cancellationToken);
    var renewals = 0;

    await Assert.ThrowsAsync<UnauthorizedAccessException>(() => fixture.Jar.RenewAsync((_, _, _) =>
    {
      Interlocked.Increment(ref renewals);
      return Task.FromException<NativeSessionRefreshResponse>(
          new InvalidOperationException("The replacement session was selected for renewal."));
    }, bootstrap: false, previousEpoch, cancellationToken));

    Assert.Equal(0, renewals);
    Assert.Equal("replacement-st", fixture.Jar.CookieContainer.GetCookies(Origin)["st"]?.Value);
  }

  private sealed class ReviewDispatchGate(int ordinal, HttpMessageHandler inner, string path = "/api/v1/posts")
      : DelegatingHandler(inner)
  {
    private int requests;
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.RequestUri!.AbsolutePath == path && Interlocked.Increment(ref requests) == ordinal)
      {
        Entered.TrySetResult();
        await Release.Task.WaitAsync(cancellationToken);
      }
      return await base.SendAsync(request, cancellationToken);
    }
  }
}
