using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Auth;

public sealed class SessionCookiePersistenceHandler : DelegatingHandler
{
  private readonly SessionCookieJar cookieJar;

  public SessionCookiePersistenceHandler(SessionCookieJar cookieJar, HttpMessageHandler innerHandler)
      : base(innerHandler)
  {
    this.cookieJar = cookieJar ?? throw new ArgumentNullException(nameof(cookieJar));
    var handler = innerHandler;
    while (handler is DelegatingHandler delegating) handler = delegating.InnerHandler!;
    if (handler is SocketsHttpHandler sockets)
    {
      sockets.UseCookies = false;
      sockets.AllowAutoRedirect = false;
    }
    if (handler is HttpClientHandler http)
    {
      http.UseCookies = false;
      http.AllowAutoRedirect = false;
    }
  }

  protected override async Task<HttpResponseMessage> SendAsync(
      HttpRequestMessage request,
      CancellationToken cancellationToken)
  {
    ArgumentNullException.ThrowIfNull(request);

    var uri = request.RequestUri ?? throw new InvalidOperationException("Request URI is unavailable.");
    var sessionRequest = request.Method == HttpMethod.Patch && uri.AbsolutePath == VouchaApiEndpoints.SessionPath &&
        request.Options.TryGetValue(ClientMetadataHandler.CoordinatedRotation, out var coordinated) && coordinated;
    var authenticationIntent = request.Options.TryGetValue(
        ClientMetadataHandler.AuthenticationDispatch, out var intent) ? intent : (long?)null;
    var expectedSessionEpoch = request.Options.TryGetValue(
        ClientMetadataHandler.ExpectedSessionEpoch, out var epoch) ? epoch : (long?)null;
    var snapshot = await cookieJar.PrepareRequestAsync(
        uri, sessionRequest, authenticationIntent, expectedSessionEpoch, cancellationToken).ConfigureAwait(false);
    var logout = uri.AbsolutePath == VouchaApiEndpoints.LogoutPath && cookieJar.IsFirstParty(uri);
    var cookies = logout && request.Headers.TryGetValues("Cookie", out var captured)
        ? string.Join("; ", captured) : snapshot.Header;
    request.Headers.Remove("Cookie");
    if (!string.IsNullOrEmpty(cookies)) request.Headers.TryAddWithoutValidation("Cookie", cookies);
    request.Options.Set(ClientMetadataHandler.SessionDispatch, (snapshot.Generation, snapshot.Revision));
    var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    if (authenticationIntent is not null && uri.AbsolutePath == VouchaApiEndpoints.MfaPasskeyVerificationPath &&
        cookieJar.IsFirstParty(uri))
    {
      // Only the verified native body may establish this session. Ignore incidental Set-Cookie
      // headers, including any on a refused or malformed second step.
      if (response.IsSuccessStatusCode)
      {
        try
        {
          cancellationToken.ThrowIfCancellationRequested();
          await response.Content.LoadIntoBufferAsync(cancellationToken).ConfigureAwait(false);
          var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
          var verified = System.Text.Json.JsonSerializer.Deserialize<MfaPasskeyVerifiedResponse>(
              body, VouchaApiJson.Options) ?? throw new InvalidDataException();
          verified.RequireMemberId();
          await cookieJar.InstallNativeLoginTokensAsync(verified.Dt.Token, verified.St.Token,
              authenticationIntent, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
          response.Dispose();
          throw;
        }
      }
      return response;
    }
    if (request.RequestUri?.AbsolutePath != VouchaApiEndpoints.LogoutPath &&
        !sessionRequest &&
        response.Headers.TryGetValues("Set-Cookie", out var setCookieHeaders))
    {
      try
      {
        using var persistTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var authenticationCommit = response.IsSuccessStatusCode &&
            request.Options.TryGetValue(ClientMetadataHandler.AuthenticationTransition, out var transition) &&
            transition && setCookieHeaders.Any(header =>
                header.TrimStart().StartsWith("dt=", StringComparison.Ordinal) || header.TrimStart().StartsWith("st=", StringComparison.Ordinal));
        await cookieJar.ApplyResponseCookiesAsync(
            request.RequestUri, setCookieHeaders, snapshot.Generation, snapshot.Revision, authenticationCommit,
            persistTimeout.Token, authenticationIntent).ConfigureAwait(false);
      }
      catch (TaskCanceledException)
      {
        // A persistence timeout should not hide the response that carried the cookies.
      }
    }

    if (authenticationIntent is not null && response.IsSuccessStatusCode &&
        uri.AbsolutePath == VouchaApiEndpoints.NativeEmailLoginPath && cookieJar.IsFirstParty(uri))
      await InstallBodyTokensAsync(response, authenticationIntent, cancellationToken).ConfigureAwait(false);

    return response;
  }

  // Native login also returns dt/st in the body; install them under the request's own intent.
  private async Task InstallBodyTokensAsync(HttpResponseMessage response, long? intent, CancellationToken cancellationToken)
  {
    await response.Content.LoadIntoBufferAsync(cancellationToken).ConfigureAwait(false);
    var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    if (SessionCookieJar.ReadNativeLoginTokens(body) is not var (device, session)) return;
    await cookieJar.InstallNativeLoginTokensAsync(device, session, intent, cancellationToken).ConfigureAwait(false);
  }
}
