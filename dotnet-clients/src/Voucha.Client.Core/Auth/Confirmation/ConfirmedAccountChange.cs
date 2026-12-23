using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Auth;

/// <summary>Runs a protected change that asks again when the server refuses the proof.</summary>
public static class ConfirmedAccountChange
{
  /// <param name="isSameSession">Pinned when the member asked, so every attempt belongs to that session.</param>
  /// <param name="isCurrent">Whether the screen still wants the result.</param>
  /// <param name="send">Confirms and sends one attempt.</param>
  /// <returns>Null when nothing was changed: the member cancelled, or the session or screen moved on.</returns>
  public static async Task<T?> SendAsync<T>(Func<bool> isSameSession, Func<bool> isCurrent, Func<Task<T>> send)
      where T : class
  {
    ArgumentNullException.ThrowIfNull(isSameSession);
    ArgumentNullException.ThrowIfNull(isCurrent);
    ArgumentNullException.ThrowIfNull(send);
    while (isSameSession() && isCurrent())
    {
      try
      {
        return await send().ConfigureAwait(true);
      }
      catch (VouchaApiException ex) when (ex.IsMfaReauthRequired)
      {
        // The proof was refused. The next attempt asks for a new one.
      }
      // Any other cancellation may follow the request reaching the server, so the caller handles it.
      catch (AccountChangeNotSentException)
      {
        return null;
      }
    }
    return null;
  }
}
