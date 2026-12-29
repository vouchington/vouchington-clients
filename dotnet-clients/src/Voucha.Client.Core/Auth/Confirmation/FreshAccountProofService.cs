using System.Text.Json;
using System.Text.Json.Serialization;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Auth;

public interface IReAuthProviderAssertion
{
  Task<string> GetCredentialAsync(string provider, string nonce, CancellationToken cancellationToken);
}

public interface IFreshAccountProofService
{
  Task<ReAuthMethodsResponse> DiscoverAsync(CancellationToken cancellationToken);
  Task<EmailCodeSendResult> RequestEmailAsync(CancellationToken cancellationToken);
  Task<string> VerifyCodeAsync(bool email, string code, CancellationToken cancellationToken);
  Task<ConfirmationPasskeyPage> FetchPasskeysAsync(string? after, CancellationToken cancellationToken);
  Task<string> VerifyPasskeyAsync(string id, CancellationToken cancellationToken, Action? willVerify = null);
  Task<string> VerifyProviderAsync(string provider, CancellationToken cancellationToken, Action? willVerify = null);
}

public sealed record ConfirmationPasskey(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string? Name);

public sealed record ConfirmationPasskeyPage(
    [property: JsonPropertyName("results")] IReadOnlyList<ConfirmationPasskey> Results,
    [property: JsonPropertyName("page_info")] PageInfo PageInfo);

public sealed class FreshAccountProofService(
    VouchaApiClient client,
    IPasskeyAssertionProvider passkeys,
    IReAuthProviderAssertion sdk,
    FreshAccountBroker broker, TimeProvider? timeProvider = null) : IFreshAccountProofService
{
  private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;

  public Task<ReAuthMethodsResponse> DiscoverAsync(CancellationToken cancellationToken) =>
      client.SendAsync<ReAuthMethodsResponse>(VouchaApiEndpoints.ReAuthMethods(), cancellationToken);

  public Task<EmailCodeSendResult> RequestEmailAsync(CancellationToken cancellationToken) =>
      client.RequestReAuthEmailCodeAsync(cancellationToken);

  public async Task<string> VerifyCodeAsync(bool email, string code, CancellationToken cancellationToken) =>
      (await client.SendAsync<ReAuthTokenResponse>(email
          ? VouchaApiEndpoints.VerifyReAuthEmailCode(code)
          : VouchaApiEndpoints.VerifyReAuthTotp(code), cancellationToken).ConfigureAwait(false)).ReAuthToken;

  public Task<ConfirmationPasskeyPage> FetchPasskeysAsync(string? after, CancellationToken cancellationToken) =>
      client.FetchConfirmationPasskeysAsync(after, cancellationToken);

  public async Task<string> VerifyPasskeyAsync(string id, CancellationToken cancellationToken, Action? willVerify = null)
  {
    var response = await client.SendAsync<ReAuthPasskeyOptionsResponse>(
        VouchaApiEndpoints.ReAuthPasskeyOptions(id), cancellationToken).ConfigureAwait(true);
    var options = response.Options;
    if (string.IsNullOrWhiteSpace(response.FlowId) || options is null || string.IsNullOrWhiteSpace(options.Challenge) ||
        string.IsNullOrWhiteSpace(options.RpId) || options.AllowCredentials is not { Count: > 0 } ||
        options.AllowCredentials.Any(item => string.IsNullOrWhiteSpace(item.Id) || item.Type != "public-key"))
      throw new InvalidOperationException();
    var assertion = await passkeys.GetAssertionAsync(new PasskeyAuthenticationOptions(
        options.Challenge, options.RpId, options.UserVerification,
        options.AllowCredentials?.Select(item => new PasskeyCredentialDescriptor(item.Id)).ToArray()),
        cancellationToken).ConfigureAwait(false);
    willVerify?.Invoke();
    return (await client.SendAsync<ReAuthTokenResponse>(VouchaApiEndpoints.VerifyReAuthPasskey(
        id, response.FlowId, JsonSerializer.SerializeToElement(assertion, VouchaApiJson.Options)),
        cancellationToken).ConfigureAwait(false)).ReAuthToken;
  }

  public async Task<string> VerifyProviderAsync(string provider, CancellationToken cancellationToken, Action? willVerify = null)
  {
    if (provider is not ("apple" or "google"))
      return await broker.VerifyAsync(provider, cancellationToken, willVerify).ConfigureAwait(false);
    var challenge = await client.SendAsync<ReAuthProviderChallengeResponse>(
        VouchaApiEndpoints.ReAuthProviderChallenge(provider), cancellationToken).ConfigureAwait(true);
    if (string.IsNullOrWhiteSpace(challenge.FlowId) || string.IsNullOrWhiteSpace(challenge.Nonce) ||
        challenge.ExpiresAt <= clock.GetUtcNow()) throw new InvalidOperationException();
    string credential;
    try
    {
      credential = await sdk.GetCredentialAsync(provider, challenge.Nonce, cancellationToken).ConfigureAwait(false);
    }
    catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested &&
        exception.InnerException is not TimeoutException)
    {
      // The provider UI was dismissed, or it stayed open past the challenge.
      throw new ReAuthInterruptedException(challenge.ExpiresAt <= clock.GetUtcNow()
          ? ReAuthInterruption.Expired : ReAuthInterruption.Canceled, exception);
    }
    cancellationToken.ThrowIfCancellationRequested();
    if (challenge.ExpiresAt <= clock.GetUtcNow()) throw new ReAuthInterruptedException(ReAuthInterruption.Expired);
    willVerify?.Invoke();
    return (await client.SendAsync<ReAuthTokenResponse>(VouchaApiEndpoints.VerifyReAuthProvider(
        provider, challenge.FlowId, credential), cancellationToken).ConfigureAwait(false)).ReAuthToken;
  }
}
