using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Auth;

public sealed partial class MfaPasskeyTests
{
  private const string Attempt = "00000000-0000-7000-8000-000000000731";
  private const string Member = "00000000-0000-7000-8000-000000000701";
  private static readonly Uri Origin = new("https://voucha.ai");
  private static readonly string Retry = UiLocalization.English.Localize(
      UiMessageKey.ExtractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96);

  private static RecordedResponse Reply(string fixture, HttpStatusCode status = HttpStatusCode.OK) =>
      new(ApiFixtureLoader.LoadResponse("native.auth.mfa.passkeys." + fixture), status);

  private static AuthViewModel Model(HttpClient http, ISessionStore store, Provider provider)
  {
    var model = new AuthViewModel(new AuthenticationService(new VouchaApiClient(http), store, provider), store);
    model.AcceptMfaChallenge(Attempt);
    return model;
  }

  [Fact]
  public async Task RefusedAssertionCanRetryWithFreshOptionsAndInstallBodyTokensBeforeRefresh()
  {
    const string refresh = """{"session":{"dt":"rotated-dt","st":"rotated-st","dte":3600,"ste":900,"secure":true,"session":{"client":"dotnet"}}}""";
    var verified = JsonNode.Parse(Reply("verified").Body)!;
    // The canonical placeholders have no expiry. Only this transport test needs exp-bearing tokens.
    verified["dt"]!["token"] = "h.eyJleHAiOjQxMDI0NDQ4MDB9.device";
    verified["st"]!["token"] = "h.eyJleHAiOjQxMDI0NDQ4MDB9.session";
    using var transport = new RecordingHandler([
        new(refresh), Reply("options"), Reply("rejected", HttpStatusCode.Unauthorized),
        Reply("options"), new(verified.ToJsonString()), new(ApiFixtureLoader.LoadResponse("native.auth.session.refresh.rotated")),
        new(JsonSerializer.Serialize(new { identity = new { id = Member, username = "alice" } })),
    ]);
    using var jar = new SessionCookieJar(new CookieContainer(), Origin, new TestSessionCookiePersistence());
    using var http = new HttpClient(new ClientMetadataHandler(new(ClientPlatform.Windows, "test"),
        Origin, jar, new SessionCookiePersistenceHandler(jar, transport)))
    { BaseAddress = Origin };
    var store = new CookieSessionStore(new VouchaApiClient(http), jar);
    using var model = Model(http, store, new Provider());
    await model.SignInWithPasskeyAsync(TestContext.Current.CancellationToken);
    Assert.Equal(Retry, model.StatusMessage);
    Assert.False(model.IsAuthenticated);
    Assert.Equal(3, transport.Requests.Count);

    await model.SignInWithPasskeyAsync(TestContext.Current.CancellationToken);

    Assert.Equal(Member, store.Current.Identity?.Id);
    Assert.True(model.IsAuthenticated);
    Assert.Equal(7, transport.Requests.Count);
    Assert.Contains("h.eyJleHAiOjQxMDI0NDQ4MDB9.device", transport.Requests[5].Body, StringComparison.Ordinal);
    Assert.Contains("h.eyJleHAiOjQxMDI0NDQ4MDB9.session", transport.Requests[5].Body, StringComparison.Ordinal);
    foreach (var (index, id) in new[] { (1, "options"), (2, "rejected"), (3, "options"), (4, "verified") })
    {
      var request = transport.Requests[index];
      var fixture = ApiFixtureLoader.ManifestFixtures.Single(item => item.Id == "native.auth.mfa.passkeys." + id);
      Assert.Equal(HttpMethod.Post, request.Method);
      Assert.Equal(fixture.Path, request.PathAndQuery);
      Assert.True(JsonNode.DeepEquals(JsonNode.Parse(fixture.RequestBody!.Value.GetRawText()), JsonNode.Parse(request.Body!)));
    }
  }

  [Theory]
  [InlineData("{}")]
  [InlineData("null")]
  [InlineData("invalid")]
  public async Task MalformedSuccessCannotInstallOrPublishAnIdentity(string body)
  {
    using var handler = new RecordingHandler([
        new("""{"session":{"dt":"bootstrap","st":"anonymous","dte":3600,"ste":900,"secure":true,"session":{"client":"dotnet"}}}"""),
        Reply("options"), new(body),
    ]);
    var cookies = new CookieContainer();
    using var jar = new SessionCookieJar(cookies, Origin, new TestSessionCookiePersistence());
    using var http = new HttpClient(new ClientMetadataHandler(new(ClientPlatform.Windows, "test"),
        Origin, jar, new SessionCookiePersistenceHandler(jar, handler)))
    { BaseAddress = Origin };
    var store = new CookieSessionStore(new VouchaApiClient(http), jar);
    using var model = Model(http, store, new Provider());

    await model.SignInWithPasskeyAsync(TestContext.Current.CancellationToken);

    Assert.Equal(Retry, model.StatusMessage);
    Assert.False(model.IsAuthenticated);
    Assert.Equal(3, handler.Requests.Count);
    Assert.Equal("bootstrap", cookies.GetCookies(Origin)["dt"]?.Value);
  }

  [Fact]
  public async Task ARefreshedIdentityIsRequiredForSuccess()
  {
    using var handler = new RecordingHandler([Reply("options"), Reply("verified")]);
    using var http = new HttpClient(handler) { BaseAddress = Origin };
    using var model = Model(http, new AnonymousSessionStore(), new Provider());

    await model.SignInWithPasskeyAsync(TestContext.Current.CancellationToken);

    Assert.Equal(Retry, model.StatusMessage);
    Assert.False(model.IsAuthenticated);
    Assert.Equal(2, handler.Requests.Count);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ExpirationClearsTheAttemptAtEitherStep(bool atOptions)
  {
    var expired = Reply("expired", HttpStatusCode.Unauthorized);
    using var handler = new RecordingHandler(atOptions ? [expired] : [Reply("options"), expired]);
    using var http = new HttpClient(handler) { BaseAddress = Origin };
    using var model = Model(http, new AnonymousSessionStore(), new Provider());
    await model.SignInWithPasskeyAsync(TestContext.Current.CancellationToken);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.SharedLoginAttemptExpired), model.StatusMessage);
    await model.VerifyTotpAsync(TestContext.Current.CancellationToken);
    Assert.Equal("No MFA challenge is active.", model.StatusMessage);
    Assert.Equal(atOptions ? 1 : 2, handler.Requests.Count);
  }

  [Fact]
  public async Task ReplacementFencesLatePromptAndIgnoresDoubleTap()
  {
    using var handler = new RecordingHandler([Reply("options")]);
    using var http = new HttpClient(handler) { BaseAddress = Origin };
    var provider = new Provider { Hold = true };
    using var model = Model(http, new AnonymousSessionStore(), provider);
    var pending = model.SignInWithPasskeyAsync(TestContext.Current.CancellationToken);
    await provider.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
    await model.SignInWithPasskeyAsync(TestContext.Current.CancellationToken);
    model.AcceptMfaChallenge("new");
    provider.Release.SetResult();
    await pending;
    Assert.Single(handler.Requests);
    Assert.False(model.IsAuthenticated);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.NativeDotnetAuthMfaCodeRequired), model.StatusMessage);
  }

  [Fact]
  public async Task WrongRelyingPartyDoesNotOpenProvider()
  {
    var options = Reply("options").Body.Replace("voucha.ai", "example.test", StringComparison.Ordinal);
    using var handler = new RecordingHandler(options);
    using var http = new HttpClient(handler) { BaseAddress = Origin };
    var provider = new Provider();
    using var model = Model(http, new AnonymousSessionStore(), provider);
    await model.SignInWithPasskeyAsync(TestContext.Current.CancellationToken);
    Assert.Equal(Retry, model.StatusMessage);
    Assert.False(provider.Started.Task.IsCompleted);
  }

  private sealed class Provider : IPasskeyAssertionProvider
  {
    public bool SupportsMfa => true;
    public bool Hold { get; init; }
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<PasskeyAssertionResponse> GetAssertionAsync(PasskeyAuthenticationOptions options,
        CancellationToken cancellationToken = default)
    {
      Started.TrySetResult();
      if (Hold) await Release.Task;
      var assertion = ApiFixtureLoader.ManifestFixtures.Single(item => item.Id == "native.auth.mfa.passkeys.verified")
          .RequestBody!.Value.GetProperty("response").Deserialize<PasskeyAssertionResponse>(VouchaApiJson.Options)!;
      Assert.Equal(assertion.Id, Assert.Single(options.AllowCredentials!).Id);
      return assertion;
    }
  }
}
