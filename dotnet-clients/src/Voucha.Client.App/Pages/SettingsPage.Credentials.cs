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
      await Navigation.PushAsync(new SignInMethodsPage(methods));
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
