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
  public async Task PasskeyRegistrationPromptsOnlyForVerificationAndNeverReusesARefusedProof()
  {
    using var handler = new RecordingHandler([
        Fixture("passkeys.registration.options"),
        Fixture("totp.remove.refused", HttpStatusCode.Forbidden),
        Fixture("passkeys.registration.verify"),
    ]);
    using var http = Client(handler);
    var confirmation = new Confirmation(null, "refused", "accepted");
    var api = new VouchaApiClient(http, confirmation);
    var token = TestContext.Current.CancellationToken;
    var challenge = await api.SendAsync<PasskeyRegistrationOptionsResponse>(VouchaApiEndpoints.PasskeyRegistrationOptions(), token);
    Assert.Empty(confirmation.Prompts);
    Assert.Equal("voucha.ai", challenge.Options.Rp.Id);
    Assert.Equal([-8, -7, -257], challenge.Options.PubKeyCredParams.Select(parameter => parameter.Alg));

    ApiRequest verify;
    using (var document = JsonDocument.Parse("""{"id":"opaque","type":"public-key"}"""))
    {
      verify = VouchaApiEndpoints.VerifyPasskeyRegistration(null, document.RootElement);
    }

    await Assert.ThrowsAsync<AccountChangeNotSentException>(() => api.SendAsync<VerifiedPasskey>(verify, token));
    Assert.Single(handler.Requests);
    var refusal = await Assert.ThrowsAsync<VouchaApiException>(() => api.SendAsync<VerifiedPasskey>(verify, token));
    Assert.Equal(HttpStatusCode.Forbidden, refusal.StatusCode);
    Assert.Equal(2, handler.Requests.Count);
    Assert.Equal("refused", Field(handler.Requests[1], "re_auth_token"));

    var result = await api.SendAsync<VerifiedPasskey>(verify, token);
    Assert.Equal("Device", result.Passkey.Name);
    Assert.Equal("accepted", Field(handler.Requests[2], "re_auth_token"));
    using var body = JsonDocument.Parse(handler.Requests[2].Body!);
    Assert.False(body.RootElement.TryGetProperty("name", out _));
    Assert.Equal("opaque", body.RootElement.GetProperty("response").GetProperty("id").GetString());
    Assert.All(confirmation.Prompts, prompt => Assert.Equal(UiMessageKey.ExtractedMyPasskeyManagerAddPasskeyFfc92f64, prompt));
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
    public List<UiMessageKey?> Prompts { get; } = [];
    public Action? OnPrompt { get; set; }
    public Func<bool> PinSession() => () => true;
    public Task<AccountChangeProof> ConfirmAsync(UiMessageKey? description, CancellationToken cancellationToken)
    {
      var token = tokens[Prompts.Count];
      Prompts.Add(description);
      OnPrompt?.Invoke();
      return token is null ? throw new OperationCanceledException(cancellationToken)
          : Task.FromResult(new AccountChangeProof(token, () => true));
    }
  }

  private sealed class Sessions : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public SessionSnapshot Current { get; private set; } = new(new User("account", "member"));
    public void Replace()
    {
      Current = Current with { NativeSessionEpoch = 1 };
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
    }

    public Task RefreshAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken) => Task.CompletedTask;
  }
}
