using System.Text.Json;
using Voucha.Client.Core.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed class NativeSessionContractTests
{
  [Fact]
  public void PublishedLoginFixturesDecodeIntoTheirDtos()
  {
    var login = Decode<NativeEmailLoginAuthenticatedResponse>("native.auth.email-address.login.authenticated");
    Assert.Equal("user", login.User.EntityType);
    Assert.Null(login.User.AccountType);
    Assert.Equal(login.Sid, login.Session.Sid);
    Assert.Equal(login.Uid, login.St.Payload.Uid);
    Assert.Null(login.Dt.Payload.Sid);

    var mfa = Decode<NativeEmailLoginMfaResponse>("native.auth.email-address.login.mfa");
    Assert.True(mfa.MfaRequired);

    var tokens = Decode<NativeEmailTokenResponse>("native.auth.email-address.tokens");
    Assert.Equal("fixture@example.test", tokens.EmailAddress);
    Assert.Equal(60, tokens.ResendAfterSeconds);
  }

  [Fact]
  public void PublishedMcpTokenFixtureDecodes()
  {
    var token = Decode<NativeSessionMcpTokenResponse>("native.oauth.session-mcp-token.ios");
    Assert.Equal("Bearer", token.TokenType);
    Assert.Equal(3600, token.ExpiresIn);
  }

  [Fact]
  public void MintSendsTheNativeMintHeader()
  {
    var request = VouchaApiEndpoints.MintNativeSessionMcpToken("macos");
    Assert.Equal(HttpMethod.Post, request.Method);
    Assert.Equal("1", request.Headers["x-voucha-native-mcp-mint"]);
  }

  [Fact]
  public void NativeEmailRequestKeepsTurnstileAndLocaleWhenGivenAndOmitsThemOtherwise()
  {
    Assert.Equal("""{"emailAddress":"a@example.com"}""",
        JsonSerializer.Serialize(VouchaApiEndpoints.RequestNativeEmailOtp("a@example.com").Body, VouchaApiJson.Options));
    var request = VouchaApiEndpoints.RequestNativeEmailOtp("a@example.com", "turnstile", "fr");
    Assert.Equal("/api/v1/auth/native/email-address/tokens", request.Path);
    Assert.Equal("""{"emailAddress":"a@example.com","cfTurnstileResponse":"turnstile","ui_locale":"fr"}""",
        JsonSerializer.Serialize(request.Body, VouchaApiJson.Options));
    Assert.DoesNotContain(request.Headers.Keys, name => name.Equals("Origin", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("Sec-Fetch-", StringComparison.OrdinalIgnoreCase));
  }

  [Fact]
  public void PublishedSessionsAndGrantsKeepMcpAttestationFields()
  {
    var sessions = Decode<AuthSessionListResponse>("native.auth.sessions.default");
    Assert.Empty(sessions.Results[0].McpConnections!);
    var connection = Assert.Single(sessions.Results[1].McpConnections!);
    Assert.Equal("attested", connection.AttestationStatus);
    Assert.Equal("Vouchington iOS", connection.ClientName);

    var grant = Assert.Single(Decode<OAuthGrantListResponse>("native.my.oauth-grants.paginated").Results);
    Assert.Null(grant.SessionId);
    Assert.Null(grant.AttestationStatus);
  }

  private static T Decode<T>(string fixtureId) =>
      JsonSerializer.Deserialize<T>(ApiFixtureLoader.LoadResponse(fixtureId), VouchaApiJson.Options)!;
}
