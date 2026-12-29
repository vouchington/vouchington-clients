namespace Voucha.Client.App.Pages;

public partial class AuthPage
{
  private async void OnPasskeyClicked(object? sender, EventArgs e) =>
      await viewModel.SignInWithPasskeyAsync();
}
