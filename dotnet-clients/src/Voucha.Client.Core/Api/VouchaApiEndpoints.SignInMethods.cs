using System.Text.Json.Serialization;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Api;

public static partial class VouchaApiEndpoints
{
  private static string MethodsPath(bool passkeys) => passkeys ? "/api/v1/auth/passkeys" : "/api/v1/auth/totp";

  public static ApiRequest SignInMethods(bool passkeys, string? after = null) =>
      Get(MethodsPath(passkeys), Query(("after", after)));

  public static ApiRequest RemoveSignInMethod(bool passkeys, string id)
  {
    var request = new ApiRequest(HttpMethod.Delete, $"{MethodsPath(passkeys)}/{Path(id)}");
    return request.ConfirmWith(null, proof => request with { Body = new ReAuthTokenBody(proof) });
  }

  public static ApiRequest StartAuthenticatorSetup(string? name)
  {
    var request = new ApiRequest(HttpMethod.Post, MethodsPath(false))
    {
      ConfirmationDescription = UiMessageKey.ExtractedMyTotpManagerAddAuthenticator5e75b362,
    };
    return request.ConfirmWith(null, proof => request with { Body = new SetupBody(name, proof) });
  }

  public static ApiRequest VerifyAuthenticatorSetup(string id, string code)
  {
    var request = new ApiRequest(HttpMethod.Post, "/api/v1/auth/totp/setup/verification")
    {
      ConfirmationDescription = UiMessageKey.ExtractedTotpManagerSetupFlowVerifyAndSave42090fcb,
    };
    return request.ConfirmWith(null, proof => request with
    {
      Body = new VerifyBody(id, TotpVerificationCode.RequireValid(code), proof),
    });
  }

  private sealed record SetupBody(
      [property: JsonPropertyName("name"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name,
      [property: JsonPropertyName("re_auth_token")] string Proof);

  private sealed record VerifyBody(
      [property: JsonPropertyName("authenticator_id")] string Id,
      [property: JsonPropertyName("code")] string Code,
      [property: JsonPropertyName("re_auth_token")] string Proof);
}

public sealed record SignInMethod(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("device_type")] string? DeviceType = null,
    [property: JsonPropertyName("is_backed_up")] bool? IsBackedUp = null,
    [property: JsonPropertyName("last_used_at")] DateTimeOffset? LastUsedAt = null);

public sealed record SignInMethodPage(
    [property: JsonPropertyName("results")] IReadOnlyList<SignInMethod> Results,
    [property: JsonPropertyName("page_info")] PageInfo PageInfo);

public sealed class AuthenticatorSetup
{
  [JsonPropertyName("authenticator")] public required SignInMethod Authenticator { get; init; }
  [JsonPropertyName("uri")] public required Uri EnrollmentUri { get; init; }
  [JsonPropertyName("secret")] public required string Secret { get; init; }
}

public sealed record VerifiedAuthenticator([property: JsonPropertyName("authenticator")] SignInMethod Authenticator);
