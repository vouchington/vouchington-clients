using Voucha.Client.Core.Api;
using Voucha.Client.Core.Settings;

namespace Voucha.Client.App.Pages;

public partial class SettingsPage
{
  private readonly VouchaApiClient signInClient;

  private async void OnPasskeysClicked(object? sender, EventArgs args) => await ShowMethodsAsync(true);

  private async void OnAuthenticatorsClicked(object? sender, EventArgs args) => await ShowMethodsAsync(false);

  private async Task ShowMethodsAsync(bool passkeys)
  {
    var methods = new SignInMethodsViewModel(signInClient, sessionStore, passkeys);
    try
    {
      Func<PasskeyRegistrationOptions, CancellationToken, Task<System.Text.Json.JsonElement>>? register = null;
#if WINDOWS
      if (passkeys && sessionStore.Current.Identity?.Id is { Length: > 0 } accountId &&
          serviceProvider.GetService(typeof(Voucha.Client.Core.Auth.IPasskeyAssertionProvider))
              is PlatformPasskeyAssertionProvider { CanRegister: true } provider)
      {
        register = (options, token) => provider.RegisterAsync(accountId, options, token);
      }
#endif
      await Navigation.PushAsync(new SignInMethodsPage(methods, register));
    }
    catch
    {
      methods.Dispose();
      throw;
    }
  }

  private async void OnLoadMoreOAuthGrantsRequested(object? sender, EventArgs args)
  {
    await viewModel.LoadMoreOAuthGrantsAsync().ConfigureAwait(true);
    RearmSettingsPagination(sender);
  }
}
