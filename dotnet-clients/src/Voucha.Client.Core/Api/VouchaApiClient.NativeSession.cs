namespace Voucha.Client.Core.Api;

public sealed partial class VouchaApiClient
{
  internal Task<NativeSessionMcpTokenResponse> MintNativeSessionMcpTokenAsync(
      string clientApp, long sessionEpoch, CancellationToken cancellationToken) =>
      SendAsync<NativeSessionMcpTokenResponse>(
          VouchaApiEndpoints.MintNativeSessionMcpToken(clientApp) with
          {
            ExpectedSessionEpoch = sessionEpoch,
            AllowsBotChallenge = false,
          },
          cancellationToken);
}
