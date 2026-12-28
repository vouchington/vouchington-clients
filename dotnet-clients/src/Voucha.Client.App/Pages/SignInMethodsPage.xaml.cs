using System.ComponentModel;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

public partial class SignInMethodsPage : ContentPage
{
  private readonly SignInMethodsViewModel viewModel;
  private readonly Func<PasskeyRegistrationOptions, CancellationToken, Task<JsonElement>>? register;
  private bool started;

  public SignInMethodsPage(SignInMethodsViewModel viewModel,
      Func<PasskeyRegistrationOptions, CancellationToken, Task<JsonElement>>? register = null)
  {
    InitializeComponent();
    this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    this.register = viewModel.Passkeys ? register : null;
    PasskeySetup.IsVisible = this.register is not null;
    SetDynamicResource(TitleProperty, viewModel.Passkeys
        ? UiMessageKey.ExtractedMyPasskeyManagerPasskeysC87ccdb4.Value
        : UiMessageKey.ExtractedMyTotpManagerAuthenticatorAppsF06f5e1d.Value);
    BindingContext = viewModel;
    viewModel.PropertyChanged += OnMethodChanged;
    UpdateStatus();
  }

  private void OnMethodChanged(object? sender, PropertyChangedEventArgs args)
  {
    if (args.PropertyName == nameof(viewModel.Status)) UpdateStatus();
  }

  private void UpdateStatus()
  {
    if (viewModel.Status is { } key) Status.SetDynamicResource(Label.TextProperty, key.Value);
    else
    {
      Status.RemoveDynamicResource(Label.TextProperty);
      Status.ClearValue(Label.TextProperty);
    }
  }

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    if (started) return;
    started = true;
    await PageLoadGuard.RunAsync(viewModel.LoadMoreAsync);
  }

  protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
  {
    base.OnNavigatedFrom(args);
    // Keep the setup while the fresh confirmation dialog is on top of this page.
    if (args.NavigationType is NavigationType.Pop or NavigationType.PopToRoot or NavigationType.Remove)
    {
      viewModel.PropertyChanged -= OnMethodChanged;
      viewModel.Dispose();
    }
  }

  private async void OnLoadMoreClicked(object? sender, EventArgs args) => await viewModel.LoadMoreAsync();
  private async void OnStartClicked(object? sender, EventArgs args) => await viewModel.StartSetupAsync();
  private async void OnConfirmClicked(object? sender, EventArgs args) => await viewModel.ConfirmSetupAsync();
  private async void OnVerifyClicked(object? sender, EventArgs args) => await viewModel.VerifyAsync();
  private void OnCancelClicked(object? sender, EventArgs args) => viewModel.CancelSetup();

  private async void OnAddPasskeyClicked(object? sender, EventArgs args)
  {
    if (register is not null) await viewModel.AddPasskeyAsync(register);
  }

  private async void OnRemoveClicked(object? sender, EventArgs args)
  {
    if (sender is Button { CommandParameter: SignInMethod method }) await viewModel.RemoveAsync(method);
  }
}
