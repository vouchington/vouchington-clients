using System.Net;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Xunit;

namespace Voucha.Client.Core.Tests.Auth;

public sealed class AuthViewModelMfaCancellationTests
{
  [Fact]
  public async Task ClearingMfaChallengePreventsRetainedTotpSubmission()
  {
    var handler = new RecordingHandler();
    var session = new AnonymousSessionStore();
    var viewModel = new AuthViewModel(
        new AuthenticationService(
            new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") }),
            session,
            new UnusedPasskeyProvider()),
        session)
    {
      TotpCode = "123456",
    };
    viewModel.AcceptMfaChallenge("oauth-mfa-attempt");

    viewModel.ClearMfaChallenge();
    await viewModel.VerifyTotpAsync(TestContext.Current.CancellationToken);

    Assert.Equal("", viewModel.TotpCode);
    Assert.Equal("No MFA challenge is active.", viewModel.StatusMessage);
    Assert.Equal(0, handler.RequestCount);
  }

  [Theory]
  [InlineData("MFA_CODE_INVALID")]
  [InlineData("LOGIN_ATTEMPT_EXPIRED")]
  [InlineData("PASSKEY_VERIFICATION_FAILED")]
  [InlineData("OTHER")]
  public async Task VerificationUsesTheMatchingRecoveryGuidance(string code)
  {
    var body = System.Text.Json.JsonSerializer.Serialize(new { code, message = "Invalid verification code" });
    using var handler = new Voucha.Client.Core.Tests.Api.RecordingHandler(body, HttpStatusCode.Unauthorized);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new AnonymousSessionStore();
    using var model = new AuthViewModel(
        new AuthenticationService(new VouchaApiClient(http), session, new UnusedPasskeyProvider()), session);
    model.AcceptMfaChallenge("attempt");
    model.TotpCode = "123456";
    await model.VerifyTotpAsync(TestContext.Current.CancellationToken);
    var expected = code switch
    {
      "MFA_CODE_INVALID" => UiMessageKey.ExtractedAuthMfaStepInvalidVerificationCode4ed23ad3,
      "LOGIN_ATTEMPT_EXPIRED" => UiMessageKey.SharedLoginAttemptExpired,
      _ => UiMessageKey.ExtractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96,
    };
    Assert.Equal(UiLocalization.English.Localize(expected), model.StatusMessage);
    Assert.Equal("/api/v1/auth/mfa/totp/verification", Assert.Single(handler.Requests).PathAndQuery);
    Assert.False(model.IsAuthenticated);
  }

  private sealed class RecordingHandler : HttpMessageHandler
  {
    public int RequestCount { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
      RequestCount++;
      throw new InvalidOperationException("Cancelled MFA must not reach the API.");
    }
  }

  private sealed class UnusedPasskeyProvider : IPasskeyAssertionProvider
  {
    public Task<PasskeyAssertionResponse> GetAssertionAsync(
        PasskeyAuthenticationOptions options,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();
  }

}
