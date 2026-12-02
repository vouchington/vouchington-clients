using System.Net;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Agent;

/// <summary>
/// Holds the MCP access token for one native session in memory only. The token is
/// minted through the cookie-bearing API client, never persisted, and never written to refresh-token
/// storage. Mint is single-flight; <see cref="Clear"/> fences any mint still in flight.
/// </summary>
public sealed class MemberMcpSessionTokenSource : IDisposable
{
  private static readonly TimeSpan ExpirySkew = TimeSpan.FromSeconds(30);
  private readonly VouchaApiClient api;
  private readonly Uri resource;
  private readonly string clientApp;
  private readonly long sessionEpoch;
  private readonly TimeProvider time;
  private readonly Func<bool> stillCurrent;
  private readonly CancellationTokenSource lifetime = new();
  private readonly CancellationToken lifetimeToken;
  private readonly object gate = new();
  private Minted? current;
  private Task<Minted>? minting;
  private bool cleared;

  public MemberMcpSessionTokenSource(
      VouchaApiClient api, Uri resource, string clientApp, long sessionEpoch,
      Func<bool> stillCurrent, TimeProvider? time = null)
  {
    ArgumentNullException.ThrowIfNull(api);
    ArgumentNullException.ThrowIfNull(resource);
    ArgumentException.ThrowIfNullOrWhiteSpace(clientApp);
    this.api = api;
    this.resource = resource;
    this.clientApp = clientApp;
    this.sessionEpoch = sessionEpoch;
    this.time = time ?? TimeProvider.System;
    this.stillCurrent = stillCurrent ?? throw new ArgumentNullException(nameof(stillCurrent));
    lifetimeToken = lifetime.Token;
  }

  /// <summary>Takes the current session's cached token for best-effort remote close.</summary>
  internal string? TakeAccessTokenForClose()
  {
    lock (gate)
    {
      var access = !cleared && stillCurrent() ? current?.AccessToken : null;
      ClearLocked();
      return access;
    }
  }

  public async Task<string> AccessTokenAsync(CancellationToken cancellationToken = default)
  {
    cancellationToken.ThrowIfCancellationRequested();
    Task<Minted> pending;
    lock (gate)
    {
      RequireCurrentSession();
      if (current is { } live && live.ExpiresAt > time.GetUtcNow()) return live.AccessToken;
      current = null;
      pending = minting ??= Task.Run(MintAsync, CancellationToken.None);
    }
    var minted = await pending.WaitAsync(cancellationToken).ConfigureAwait(false);
    lock (gate) RequireCurrentSession();
    return minted.AccessToken;
  }

  /// <summary>A late 401 for an older token reuses a newer mint instead of minting again.</summary>
  public Task<string> RefreshIfCurrentAsync(
      string rejectedAccessToken, CancellationToken cancellationToken = default)
  {
    lock (gate)
    {
      if (current is { } live && live.AccessToken == rejectedAccessToken) current = null;
    }
    return AccessTokenAsync(cancellationToken);
  }

  /// <summary>Drops the token at sign-out or session change and fences any mint in flight.</summary>
  public void Clear()
  {
    lock (gate) ClearLocked();
  }

  private void ClearLocked()
  {
    if (cleared) return;
    cleared = true;
    current = null;
    minting = null;
    _ = lifetime.CancelAsync();
  }

  private void RequireCurrentSession()
  {
    if (!cleared && stillCurrent()) return;
    ClearLocked();
    throw new McpUnauthorizedException();
  }

  private async Task<Minted> MintAsync()
  {
    try
    {
      lock (gate) RequireCurrentSession();
      NativeSessionMcpTokenResponse response;
      try
      {
        response = await api
            .MintNativeSessionMcpTokenAsync(clientApp, sessionEpoch, lifetimeToken)
            .ConfigureAwait(false);
      }
      catch (OperationCanceledException) when (lifetimeToken.IsCancellationRequested)
      {
        throw new McpUnauthorizedException();
      }
      catch (Exception error) when (error is UnauthorizedAccessException or
          VouchaApiException { StatusCode: HttpStatusCode.Unauthorized })
      {
        throw new McpUnauthorizedException("The native session cannot mint an MCP token.", error);
      }
      var minted = Validate(response);
      lock (gate)
      {
        RequireCurrentSession();
        current = minted;
      }
      return minted;
    }
    finally
    {
      lock (gate) minting = null;
    }
  }

  private Minted Validate(NativeSessionMcpTokenResponse response)
  {
    if (!string.Equals(response.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase) ||
        string.IsNullOrWhiteSpace(response.AccessToken) || response.ExpiresIn <= 0 ||
        !Uri.TryCreate(response.Resource, UriKind.Absolute, out var granted) || granted != resource)
      throw new InvalidDataException("The minted MCP token does not match the MCP resource.");
    return new Minted(
        response.AccessToken, time.GetUtcNow().AddSeconds(response.ExpiresIn) - ExpirySkew);
  }

  public void Dispose()
  {
    Clear();
    lifetime.Dispose();
  }

  private sealed record Minted(string AccessToken, DateTimeOffset ExpiresAt);
}
