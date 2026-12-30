namespace Voucha.Client.App.Pages;

public partial class AuthPage
{
  private async void OnVerifyTotpClicked(object? sender, EventArgs e)
    => await viewModel.VerifyTotpAsync();

  private async void OnPasskeyClicked(object? sender, EventArgs e) =>
      await viewModel.SignInWithPasskeyAsync();
}
