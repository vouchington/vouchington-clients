using System.Text.Json;
using System.Text.Json.Serialization;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Api;

public static partial class VouchaApiEndpoints
{
  private const string RegistrationPath = "/api/v1/auth/passkeys/registration";

  public static ApiRequest PasskeyRegistrationOptions() =>
      new(HttpMethod.Post, $"{RegistrationPath}/options") { Body = new { } };

  public static ApiRequest VerifyPasskeyRegistration(string? name, JsonElement response)
  {
    // The platform document can be disposed while the confirmation dialog is open.
    var credential = response.Clone();
    var request = new ApiRequest(HttpMethod.Post, $"{RegistrationPath}/verify")
    {
      ConfirmationDescription = UiMessageKey.ExtractedMyPasskeyManagerAddPasskeyFfc92f64,
    };
    return request.ConfirmWith(null, proof => request with { Body = new RegistrationBody(name, credential, proof) });
  }

  private sealed record RegistrationBody(
      [property: JsonPropertyName("name"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name,
      [property: JsonPropertyName("response")] JsonElement Response,
      [property: JsonPropertyName("re_auth_token")] string Proof);
}

public sealed record VerifiedPasskey([property: JsonPropertyName("passkey")] SignInMethod Passkey);

public sealed record PasskeyRegistrationOptionsResponse(
    [property: JsonPropertyName("options")] PasskeyRegistrationOptions Options);

public sealed record PasskeyRegistrationOptions(
    [property: JsonPropertyName("challenge")] string Challenge,
    [property: JsonPropertyName("rp")] PasskeyRelyingParty Rp,
    [property: JsonPropertyName("user")] PasskeyRegistrationUser User,
    [property: JsonPropertyName("pubKeyCredParams")] IReadOnlyList<PasskeyCredentialParameter> PubKeyCredParams,
    [property: JsonPropertyName("timeout")] int Timeout,
    [property: JsonPropertyName("attestation")] string Attestation,
    [property: JsonPropertyName("excludeCredentials")] IReadOnlyList<ReAuthPasskeyCredential> ExcludeCredentials,
    [property: JsonPropertyName("authenticatorSelection")] PasskeyAuthenticatorSelection AuthenticatorSelection,
    [property: JsonPropertyName("extensions")] PasskeyRegistrationExtensions Extensions);

public sealed record PasskeyRelyingParty(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("id")] string Id);

public sealed record PasskeyRegistrationUser(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("displayName")] string DisplayName);

public sealed record PasskeyCredentialParameter(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("alg")] int Alg);

public sealed record PasskeyAuthenticatorSelection(
    [property: JsonPropertyName("residentKey")] string ResidentKey,
    [property: JsonPropertyName("requireResidentKey")] bool RequireResidentKey,
    [property: JsonPropertyName("userVerification")] string UserVerification);

public sealed record PasskeyRegistrationExtensions([property: JsonPropertyName("credProps")] bool CredProps);
