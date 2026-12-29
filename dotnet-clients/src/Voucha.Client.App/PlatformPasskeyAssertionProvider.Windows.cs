#if WINDOWS
using System.Text.Json;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;

namespace Voucha.Client.App;

public sealed class PlatformPasskeyAssertionProvider(AppConfig config) : IPasskeyAssertionProvider
{
  public bool SupportsMfa => WindowsPasskeyAssertion.Supported(config, registrationApi);

  private int inProgress;
  private readonly WindowsPasskeyApi registrationApi = new();

#if VOUCHA_PASSKEY_REGISTRATION
  internal bool CanRegister => WindowsPasskeyRegistration.Supported(config, registrationApi);
#else
  internal bool CanRegister => false;
#endif

  internal Task<JsonElement> RegisterAsync(
      string accountId, PasskeyRegistrationOptions options, CancellationToken token)
  {
    if (!CanRegister) throw new InvalidOperationException("Windows passkey registration is unavailable.");
    return PresentAsync(window => WindowsPasskeyRegistration.Create(config, accountId, options, window, token, registrationApi), token);
  }

  public async Task<PasskeyAssertionResponse> GetAssertionAsync(
      PasskeyAuthenticationOptions options, CancellationToken cancellationToken = default)
  {
    cancellationToken.ThrowIfCancellationRequested();
    var request = PasskeyAssertionRequest.Create(options, config.WebBaseUrl ?? config.ApiBaseUrl);
    return await PresentAsync(window => WindowsPasskeyAssertion.Get(request, window, cancellationToken), cancellationToken);
  }

  private async Task<T> PresentAsync<T>(Func<nint, T> operation, CancellationToken cancellationToken)
  {
    cancellationToken.ThrowIfCancellationRequested();
    if (Interlocked.CompareExchange(ref inProgress, 1, 0) != 0)
    {
      throw new InvalidOperationException("A passkey operation is already in progress.");
    }

    try
    {
      var windowHandle = await MainThread.InvokeOnMainThreadAsync(() =>
      {
        var window = Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView
            as Microsoft.UI.Xaml.Window;
        return window is null ? throw new InvalidOperationException("A passkey presentation window is required.")
            : WinRT.Interop.WindowNative.GetWindowHandle(window);
      });
      // The Win32 call blocks while Windows owns the modal Hello/security-key UI.
      return await Task.Run(() => operation(windowHandle), cancellationToken);
    }
    finally
    {
      Volatile.Write(ref inProgress, 0);
    }
  }
}
#endif
