using Microsoft.Maui.ApplicationModel;
using Voucha.Client.Core.Auth;

namespace Voucha.Client.App.Pages;

public partial class SettingsPage
{
  private CancellationTokenSource? verificationRequest;
  internal Func<Uri, Task<bool>> OpenVerificationPage { get; init; } =
      uri => Browser.Default.OpenAsync(uri, BrowserLaunchMode.External);

  private void OnVerificationSessionChanged(object? sender, SessionChangedEventArgs args) =>
      MainThread.BeginInvokeOnMainThread(viewModel.RefreshVerificationOwner);

  private async void OnResumeIdentityVerificationClicked(object? sender, EventArgs e)
  {
    if (verificationRequest is not null) return;
    using var request = new CancellationTokenSource();
    verificationRequest = request;
    try
    {
      await viewModel.ResumeIdentityVerificationAsync(OpenVerificationPage, request.Token).ConfigureAwait(true);
    }
    finally
    {
      verificationRequest = null;
    }
  }
}
