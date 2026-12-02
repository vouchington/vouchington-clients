using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;

namespace Voucha.Client.Core.Agent;

/// <summary>Creates session-bound MCP connections; no OAuth discovery or browser is involved.</summary>
public sealed class MemberMcpSessionBoundConnectionFactory(
    Uri siteOrigin, VouchaApiClient api, ISessionStore sessionStore,
    IMemberMcpSessionConnectionFactory legacyGrantRevocationFactory,
    Func<HttpMessageHandler>? createHandler = null, string clientApp = "windows")
    : IMemberMcpSessionConnectionFactory
{
  /// <summary>
  /// Revokes grants a retired browser authorization left behind; never opens a browser. Required so a
  /// composition cannot silently skip remote revocation of those grants.
  /// </summary>
  public IMemberMcpSessionConnectionFactory LegacyGrantRevocationFactory { get; } =
      legacyGrantRevocationFactory ?? throw new ArgumentNullException(nameof(legacyGrantRevocationFactory));

  public Task<IMemberMcpSessionConnection> CreateAsync(string accountId, CancellationToken cancellationToken)
  {
    cancellationToken.ThrowIfCancellationRequested();
    var binding = sessionStore.Current.MemberBinding;
    if (binding.AccountId != accountId) throw new McpUnauthorizedException();
    bool IsCurrent() => sessionStore.Current.MemberBinding == binding;
    var client = new MemberMcpClient(siteOrigin, createHandler?.Invoke()) { IsCurrentNativeSession = IsCurrent };
    var tokens = new MemberMcpSessionTokenSource(api, client.Resource, clientApp, binding.Epoch, IsCurrent);
    return Task.FromResult<IMemberMcpSessionConnection>(new MemberMcpSessionBoundConnection(client, tokens));
  }
}
