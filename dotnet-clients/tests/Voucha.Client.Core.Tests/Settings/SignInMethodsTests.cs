using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Settings;

public sealed class SignInMethodsTests
{
  [Fact]
  public async Task SuccessfulPasskeyVerificationSurvivesSameMemberCookieRotation()
  {
    using var handler = new RecordingHandler([
        Fixture("passkeys.registration.options"),
        Fixture("passkeys.registration.verify"),
    ]);
    using var http = Client(handler);
    var confirmation = new Confirmation("proof") { SameBinding = () => handler.Requests.Count < 2 };
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, confirmation), new Sessions(), true, Recovery());
    await model.AddPasskeyAsync((_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { id = "opaque" })));
    Assert.Equal(2, handler.Requests.Count);
    Assert.Equal("Device", Assert.Single(model.Methods).Name);
    Assert.Equal(UiMessageKey.ExtractedMyPasskeyManagerPasskeyAddedSuccessfully6cfc7389, model.Status);
  }

  [Fact]
  public async Task InvalidLabelStopsBeforeConfirmationAndServerLimitStopsBeforeRegistration()
  {
    using var handler = new RecordingHandler([
        new RecordedResponse("""{"code":"PASSKEY_LIMIT_REACHED","message":"Limit"}""", HttpStatusCode.BadRequest),
    ]);
    using var http = Client(handler);
    var confirmation = new Confirmation("proof");
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, confirmation), new Sessions(), true, Recovery());
    model.Name = new string('a', 101);
    await model.AddPasskeyAsync((_, _) => throw new Xunit.Sdk.XunitException("Unexpected registration"));
    Assert.Empty(confirmation.Prompts);
    Assert.Empty(handler.Requests);
    model.Name = new string('a', 100);
    await model.AddPasskeyAsync((_, _) => throw new Xunit.Sdk.XunitException("Unexpected registration"));
    Assert.Single(handler.Requests);
    Assert.Equal(UiMessageKey.SettingsPasskeyLimit, model.Status);
  }

  [Fact]
  public async Task PasskeyRegistrationConfirmsFirstAndNeverReplaysARefusedCredential()
  {
    using var handler = new RecordingHandler([
        Fixture("passkeys.registration.options"),
        Fixture("totp.remove.refused", HttpStatusCode.Forbidden),
        new RecordedResponse("""{"results":[],"page_info":{"has_next_page":false}}"""),
        Fixture("passkeys.registration.options"),
        Fixture("passkeys.registration.verify"),
    ]);
    using var http = Client(handler);
    var confirmation = new Confirmation(null, "refused", "accepted");
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, confirmation), new Sessions(), true, Recovery());
    int ceremonies = 0;
    Task<JsonElement> Register(PasskeyRegistrationOptions options, CancellationToken token)
    {
      token.ThrowIfCancellationRequested();
      Assert.Equal("voucha.ai", options.Rp.Id);
      Assert.Equal([-8, -7, -257], options.PubKeyCredParams.Select(parameter => parameter.Alg));
      return Task.FromResult(JsonSerializer.SerializeToElement(new { id = $"opaque-{++ceremonies}" }));
    }

    await model.AddPasskeyAsync(Register);
    Assert.Empty(handler.Requests);
    Assert.Equal(0, ceremonies);
    Assert.Equal(UiMessageKey.SharedReauthConfirmationCanceled, model.Status);
    await model.AddPasskeyAsync(Register);
    Assert.Equal(UiMessageKey.SettingsPasskeyRegistrationRefused, model.Status);
    Assert.Empty(model.Methods);
    Assert.Equal(3, handler.Requests.Count);
    Assert.Equal(HttpMethod.Get, handler.Requests[2].Method);
    Assert.Equal("refused", Field(handler.Requests[1], "re_auth_token"));
    Assert.Equal(1, ceremonies);

    await model.AddPasskeyAsync(Register);
    Assert.Equal("Device", Assert.Single(model.Methods).Name);
    Assert.Equal("accepted", Field(handler.Requests[4], "re_auth_token"));
    using var body = JsonDocument.Parse(handler.Requests[4].Body!);
    Assert.False(body.RootElement.TryGetProperty("name", out _));
    Assert.Equal("opaque-2", body.RootElement.GetProperty("response").GetProperty("id").GetString());
    Assert.All(confirmation.Prompts, prompt => Assert.Equal(UiMessageKey.ExtractedMyPasskeyManagerAddPasskeyFfc92f64, prompt));
  }

  [Theory]
  [InlineData(29, "first")]
  [InlineData(30, "second")]
  public async Task PlatformCancellationRetainsOnlyUnusedUnexpiredConfirmation(int elapsed, string expected)
  {
    using var handler = new RecordingHandler([
        Fixture("passkeys.registration.options"),
        Fixture("passkeys.registration.options"),
        Fixture("passkeys.registration.verify"),
    ]);
    using var http = Client(handler);
    var clock = new RegistrationClock();
    var confirmation = new Confirmation("first", "second") { Clock = clock };
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, confirmation), new Sessions(), true, Recovery());
    await model.AddPasskeyAsync((_, _) => throw new OperationCanceledException());
    Assert.Single(handler.Requests);
    clock.Seconds = elapsed;
    await model.AddPasskeyAsync((_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { id = "opaque" })));
    Assert.Equal(expected, Field(handler.Requests[2], "re_auth_token"));
    Assert.Equal(elapsed == 30 ? 2 : 1, confirmation.Prompts.Count);
    Assert.Single(model.Methods);
  }

  private sealed class RegistrationClock : TimeProvider
  {
    public int Seconds { get; set; }
    public override long GetTimestamp() => Seconds * TimestampFrequency;
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task PasskeyVerificationStopsOnSessionReplacementOrPlatformCancellation(bool replace)
  {
    using var handler = new RecordingHandler([Fixture("passkeys.registration.options")]);
    using var http = Client(handler);
    var sessions = new Sessions();
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, new Confirmation("proof")), sessions, true, Recovery());
    await model.AddPasskeyAsync((_, token) =>
    {
      if (!replace) throw new OperationCanceledException(token);
      sessions.Replace();
      return Task.FromResult(JsonSerializer.SerializeToElement(new { id = "old" }));
    });
    Assert.Single(handler.Requests);
    Assert.Empty(model.Methods);
    if (replace) Assert.Null(model.Status);
    else Assert.Equal(UiMessageKey.ExtractedMyPasskeyManagerPasskeyRegistrationWasCancelled230bcff5, model.Status);
  }

  [Fact]
  public async Task SetupAndVerificationRequireSeparateProofsAndEraseSetupMaterial()
  {
    using var handler = new RecordingHandler([Fixture("totp.setup"), Fixture("totp.verify")]);
    using var http = Client(handler);
    var confirmation = new Confirmation("first", "second");
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, confirmation), new Sessions(), false);
    model.Name = " Fixture ";
    await model.StartSetupAsync();
    Assert.True(model.IsEnrolling);
    Assert.False(string.IsNullOrEmpty(model.Secret));
    Assert.Empty(model.Methods);
    Assert.True(model.CanConfirmSetup);
    Assert.False(model.CanEnterCode);
    await model.ConfirmSetupAsync();
    Assert.True(model.CanEnterCode);
    Assert.False(model.CanConfirmSetup);
    await model.ConfirmSetupAsync();
    model.Code = "12a456";
    await model.VerifyAsync();
    Assert.Single(handler.Requests);
    Assert.Equal(UiMessageKey.ExtractedAuthMfaStepInvalidVerificationCode4ed23ad3, model.Status);
    model.Code = "123456";
    await model.VerifyAsync();

    Assert.Equal("Fixture", Assert.Single(model.Methods).Name);
    Assert.Null(model.Secret);
    Assert.Empty(model.Code);
    Assert.Empty(model.Name);
    Assert.Equal(2, confirmation.Prompts.Count);
    Assert.NotEqual(confirmation.Prompts[0], confirmation.Prompts[1]);
    Assert.Equal("first", Field(handler.Requests[0], "re_auth_token"));
    Assert.Equal("Fixture", Field(handler.Requests[0], "name"));
    Assert.Equal("second", Field(handler.Requests[1], "re_auth_token"));
    Assert.Equal("123456", Field(handler.Requests[1], "code"));
    Assert.Equal(model.Methods[0].Id, Field(handler.Requests[1], "authenticator_id"));
  }

  [Fact]
  public async Task CanceledConfirmationNeverSubmitsSetupOrVerification()
  {
    using var handler = new RecordingHandler([Fixture("totp.setup")]);
    using var http = Client(handler);
    var confirmation = new Confirmation(null, "begin", null);
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, confirmation), new Sessions(), false);
    await model.StartSetupAsync();
    Assert.Equal(UiMessageKey.SharedReauthConfirmationCanceled, model.Status);
    Assert.Empty(handler.Requests);
    await model.StartSetupAsync();
    await model.ConfirmSetupAsync();
    Assert.False(model.CanEnterCode);
    Assert.Equal(UiMessageKey.SharedReauthConfirmationCanceled, model.Status);
    Assert.Single(handler.Requests);
    Assert.Empty(model.Code);
    Assert.True(model.IsEnrolling);
    model.CancelSetup();
    Assert.Null(model.Secret);
  }

  [Theory]
  [InlineData(false, "totp")]
  [InlineData(true, "passkeys")]
  public async Task RemovalRetriesOnlyWithNewProofAndKeepsRowUntilAccepted(bool passkeys, string path)
  {
    using var handler = new RecordingHandler([
        Fixture($"{path}.list"),
        Fixture("totp.remove.refused", HttpStatusCode.Forbidden),
        Fixture("totp.remove.staff", HttpStatusCode.Forbidden),
        new RecordedResponse(string.Empty, HttpStatusCode.NoContent),
    ]);
    using var http = Client(handler);
    var confirmation = new Confirmation(null, "refused", "retry", "accepted");
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, confirmation), new Sessions(), passkeys);
    await model.LoadMoreAsync();
    var row = Assert.Single(model.Methods);
    Assert.Equal(!passkeys, model.CanStartSetup);
    await model.RemoveAsync(row);
    Assert.Single(handler.Requests);
    Assert.Equal(UiMessageKey.SharedReauthConfirmationCanceled, model.Status);
    await model.RemoveAsync(row);
    Assert.Equal(UiMessageKey.SharedSignInMethodRemovalStaffMfa, model.Status);
    Assert.Equal(row, Assert.Single(model.Methods));
    await model.RemoveAsync(row);
    Assert.Empty(model.Methods);
    Assert.Equal(["refused", "retry", "accepted"],
        handler.Requests.Skip(1).Select(request => Field(request, "re_auth_token")));
    Assert.All(handler.Requests.Skip(1), request =>
    {
      Assert.Equal(HttpMethod.Delete, request.Method);
      Assert.Equal($"/api/v1/auth/{path}/{row.Id}", request.PathAndQuery);
    });
  }

  [Fact]
  public async Task SessionReplacementDuringConfirmationClearsEnrollmentAndCannotSendVerification()
  {
    using var handler = new RecordingHandler([Fixture("totp.setup")]);
    using var http = Client(handler);
    var sessions = new Sessions();
    var confirmation = new Confirmation("first", "second");
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, confirmation), sessions, false);
    await model.StartSetupAsync();
    Assert.True(model.IsEnrolling);
    confirmation.OnPrompt = sessions.Replace;
    await model.ConfirmSetupAsync();
    Assert.False(model.CanEnterCode);
    Assert.Null(model.Secret);
    Assert.Empty(model.Code);
    Assert.False(model.CanAct);
    Assert.Single(handler.Requests);
    Assert.Empty(model.Methods);
  }

  [Fact]
  public async Task RefusedProofRequiresANewConfirmationAndANewCode()
  {
    using var handler = new RecordingHandler([
        Fixture("totp.setup"),
        Fixture("totp.remove.refused", HttpStatusCode.Forbidden),
        Fixture("totp.verify"),
    ]);
    using var http = Client(handler);
    var confirmation = new Confirmation("begin", "refused", "accepted");
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, confirmation), new Sessions(), false);
    await model.StartSetupAsync();
    await model.ConfirmSetupAsync();
    model.Code = "654321";
    await model.VerifyAsync();
    await model.VerifyAsync();
    Assert.Equal(UiMessageKey.SharedReauthConfirmationExpired, model.Status);
    Assert.Equal(2, confirmation.Prompts.Count);
    Assert.Equal(2, handler.Requests.Count);
    Assert.True(model.CanConfirmSetup);
    Assert.Empty(model.Code);
    await model.ConfirmSetupAsync();
    model.Code = "123456";
    await model.VerifyAsync();
    Assert.Equal("accepted", Field(handler.Requests[2], "re_auth_token"));
    Assert.Equal("123456", Field(handler.Requests[2], "code"));
    Assert.False(model.CanEnterCode);
    Assert.Single(model.Methods);
  }

  [Fact]
  public async Task CancelAfterConfirmationDiscardsTheProof()
  {
    using var handler = new RecordingHandler([Fixture("totp.setup")]);
    using var http = Client(handler);
    var confirmation = new Confirmation("begin", "confirmed");
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, confirmation), new Sessions(), false);
    await model.StartSetupAsync();
    await model.ConfirmSetupAsync();
    model.Code = "123456";
    model.CancelSetup();
    await model.VerifyAsync();
    Assert.Single(handler.Requests);
    Assert.Null(model.Secret);
    Assert.False(model.CanEnterCode);
    Assert.Empty(model.Code);
  }

  [Fact]
  public async Task ContinuationRetainsCursorAndRowsOnFailure()
  {
    const string page = """
        {"results":[{"id":"prior","name":"Laptop","created_at":"2026-01-01T00:00:00Z"}],
         "page_info":{"end_cursor":"abc","has_next_page":true}}
        """;
    using var handler = new RecordingHandler([
        new RecordedResponse(page),
        new RecordedResponse("{}", HttpStatusCode.ServiceUnavailable),
        Fixture("passkeys.list"),
    ]);
    using var http = Client(handler);
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http), new Sessions(), true);
    await model.LoadMoreAsync();
    Assert.True(model.CanLoadMore);
    await model.LoadMoreAsync();
    Assert.True(model.LoadFailed);
    Assert.Equal("Laptop", Assert.Single(model.Methods).Name);
    await model.LoadMoreAsync();
    Assert.False(model.LoadFailed);
    Assert.Equal(["Laptop", "Device"], model.Methods.Select(row => row.Name));
    Assert.All(handler.Requests.Skip(1), request => Assert.Equal("/api/v1/auth/passkeys?after=abc", request.PathAndQuery));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task InterruptedCreationReconcilesOnlyUnderOriginalAccount(bool replaceSession)
  {
    var preferences = new Dictionary<string, string?>();
    using var handler = new RecordingHandler([
        Fixture("passkeys.registration.options"),
        new RecordedResponse("""{"results":[],"page_info":{"has_next_page":false}}"""),
        Fixture("passkeys.list"),
    ]);
    using var http = Client(handler);
    var sessions = new Sessions();
    var client = new VouchaApiClient(http, new Confirmation("single-use-proof"));
    using var original = new SignInMethodsViewModel(client, sessions, true, Recovery(preferences));
    await original.AddPasskeyAsync((_, _) =>
    {
      Assert.True(Guid.TryParseExact(Assert.Single(preferences).Value, "N", out _));
      if (replaceSession) sessions.Replace();
      else original.Dispose();
      return Task.FromResult(JsonSerializer.SerializeToElement(new { id = "never-forward" }));
    });
    Assert.Single(handler.Requests);
    Assert.True(Guid.TryParseExact(Assert.Single(preferences).Value, "N", out _));
    using var other = new SignInMethodsViewModel(client, new Sessions("other"), true, Recovery(preferences));
    await other.LoadMoreAsync();
    Assert.Null(other.Status);
    Assert.True(other.CanAddPasskey);
    Assert.NotNull(Assert.Single(preferences).Value);
    using var reopened = new SignInMethodsViewModel(client, sessions, true, Recovery(preferences));
    Assert.False(reopened.CanAddPasskey);
    await reopened.LoadMoreAsync();
    Assert.Equal(UiMessageKey.SettingsPasskeyRegistrationUnknown, reopened.Status);
    Assert.Equal("Device", Assert.Single(reopened.Methods).Name);
    Assert.True(reopened.CanAddPasskey);
    Assert.Null(Assert.Single(preferences).Value);
    Assert.All(handler.Requests.Skip(1), request => Assert.Equal(HttpMethod.Get, request.Method));
  }

  [Theory]
  [InlineData(HttpStatusCode.OK, false)]
  [InlineData(HttpStatusCode.RequestTimeout, false)]
  [InlineData(HttpStatusCode.ServiceUnavailable, false)]
  [InlineData(HttpStatusCode.BadRequest, true)]
  [InlineData(HttpStatusCode.Conflict, true, true)]
  public async Task VerificationRecoveryRequiresCompleteFreshListEvenAfterRestart(HttpStatusCode code, bool refused, bool limit = false)
  {
    var preferences = new Dictionary<string, string?>();
    using var handler = new RecordingHandler([
        Fixture("passkeys.registration.options"),
        new RecordedResponse(limit ? """{"code":"PASSKEY_LIMIT_REACHED","message":"Limit"}""" : "{}", code),
        new RecordedResponse("{}", HttpStatusCode.ServiceUnavailable),
        new RecordedResponse("""
            {"results":[{"id":"prior","name":"Laptop","created_at":"2026-01-01T00:00:00Z"}],
             "page_info":{"end_cursor":"opaque","has_next_page":true}}
            """),
        Fixture("passkeys.list"),
    ]);
    using var http = Client(handler);
    var confirmation = new Confirmation("proof");
    var client = new VouchaApiClient(http, confirmation);
    using var model = new SignInMethodsViewModel(client, new Sessions(), true, Recovery(preferences));
    await model.AddPasskeyAsync((_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { id = "new" })));
    Assert.Equal(UiMessageKey.SettingsPasskeyRegistrationCheckFailed, model.Status);
    Assert.True(model.LoadFailed);
    Assert.False(model.ShowPasskeyLimit);
    Assert.False(model.CanAddPasskey);
    await model.AddPasskeyAsync((_, _) => throw new Xunit.Sdk.XunitException("Unexpected retry"));
    Assert.Single(confirmation.Prompts);
    Assert.Equal(3, handler.Requests.Count);
    model.Dispose();
    using var reopened = new SignInMethodsViewModel(client, new Sessions(), true, Recovery(preferences));
    await reopened.LoadMoreAsync();
    Assert.Equal(["Laptop", "Device"], reopened.Methods.Select(row => row.Name));
    Assert.Equal("/api/v1/auth/passkeys?after=opaque", handler.Requests.Last().PathAndQuery);
    Assert.Equal(refused ? UiMessageKey.SettingsPasskeyRegistrationRefused
        : UiMessageKey.SettingsPasskeyRegistrationUnknown, reopened.Status);
    Assert.Null(Assert.Single(preferences).Value);
    Assert.Equal(limit, reopened.ShowPasskeyLimit);
    Assert.True(reopened.CanAddPasskey);
  }

  [Fact]
  public async Task UnwritableRecoveryMarkerPreventsPlatformCreation()
  {
    using var handler = new RecordingHandler([Fixture("passkeys.registration.options")]);
    using var http = Client(handler);
    var recovery = new PasskeyRegistrationRecovery(_ => null, (_, _) => throw new UnauthorizedAccessException());
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, new Confirmation("proof")),
        new Sessions(), true, recovery);
    await model.AddPasskeyAsync((_, _) => throw new Xunit.Sdk.XunitException("Unexpected platform call"));
    Assert.Equal(UiMessageKey.SettingsPasskeyRegistrationCheckFailed, model.Status);
    Assert.False(model.CanAddPasskey);
    Assert.Single(handler.Requests);
  }

  [Fact]
  public async Task SessionReplacementWhenAcceptedResultArrivesPreservesRecovery()
  {
    var preferences = new Dictionary<string, string?>();
    using var handler = new RecordingHandler([
        Fixture("passkeys.registration.options"),
        Fixture("passkeys.registration.verify"),
        Fixture("passkeys.list"),
    ]);
    using var http = Client(handler);
    var sessions = new Sessions();
    var client = new VouchaApiClient(http, new Confirmation("proof"));
    using var original = new SignInMethodsViewModel(client, sessions, true, Recovery(preferences));
    original.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(original.Status) &&
          original.Status == UiMessageKey.ExtractedMyPasskeyManagerPasskeyAddedSuccessfully6cfc7389)
        sessions.Replace();
    };
    await original.AddPasskeyAsync((_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { id = "accepted" })));
    Assert.Empty(original.Methods);
    Assert.NotNull(Assert.Single(preferences).Value);
    using var reopened = new SignInMethodsViewModel(client, sessions, true, Recovery(preferences));
    await reopened.LoadMoreAsync();
    Assert.Equal("Device", Assert.Single(reopened.Methods).Name);
    Assert.Equal(UiMessageKey.SettingsPasskeyRegistrationUnknown, reopened.Status);
    Assert.Null(Assert.Single(preferences).Value);
    Assert.Equal(HttpMethod.Get, handler.Requests.Last().Method);
  }

  [Fact]
  public async Task LateSuccessCannotEraseAnotherAttempt()
  {
    var preferences = new Dictionary<string, string?>();
    using var handler = new RecordingHandler([
        Fixture("passkeys.registration.options"),
        Fixture("passkeys.registration.verify"),
    ]);
    using var http = Client(handler);
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, new Confirmation("proof")),
        new Sessions(), true, Recovery(preferences));
    var newer = Guid.NewGuid().ToString("N");
    await model.AddPasskeyAsync((_, _) =>
    {
      preferences[Assert.Single(preferences).Key] = newer;
      return Task.FromResult(JsonSerializer.SerializeToElement(new { id = "earlier" }));
    });
    Assert.Equal(newer, Assert.Single(preferences).Value);
    Assert.False(model.CanAddPasskey);
  }

  private static PasskeyRegistrationRecovery Recovery(Dictionary<string, string?>? values = null)
  {
    var preferences = values ?? [];
    return new PasskeyRegistrationRecovery(key => preferences.GetValueOrDefault(key),
        (key, value) => preferences[key] = value);
  }

  private static RecordedResponse Fixture(string suffix, HttpStatusCode code = HttpStatusCode.OK) =>
      new(ApiFixtureLoader.LoadResponse($"native.auth.{suffix}"), code);

  private static HttpClient Client(HttpMessageHandler handler) => new(handler) { BaseAddress = new Uri("https://example.test") };

  private static string? Field(RecordedRequest request, string field)
  {
    using var body = JsonDocument.Parse(request.Body!);
    return body.RootElement.GetProperty(field).GetString();
  }

  private sealed class Confirmation(params string?[] tokens) : IAccountChangeConfirmation
  {
    public TimeProvider? Clock { get; init; }
    public List<UiMessageKey?> Prompts { get; } = [];
    public Action? OnPrompt { get; set; }
    public Func<bool> SameBinding { get; init; } = () => true;
    public Func<bool> PinSession() => SameBinding;
    public Task<AccountChangeProof> ConfirmAsync(UiMessageKey? description, CancellationToken cancellationToken)
    {
      var token = tokens[Prompts.Count];
      Prompts.Add(description);
      OnPrompt?.Invoke();
      return token is null ? throw new OperationCanceledException(cancellationToken)
          : Task.FromResult(new AccountChangeProof(token, SameBinding, Clock is null ? null : 30, Clock));
    }
  }

  private sealed class Sessions(string accountId = "account") : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public SessionSnapshot Current { get; private set; } = new(new User(accountId, "member"));
    public void Replace()
    {
      Current = Current with { NativeSessionEpoch = 1 };
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
    }

    public Task RefreshAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken) => Task.CompletedTask;
  }
}
