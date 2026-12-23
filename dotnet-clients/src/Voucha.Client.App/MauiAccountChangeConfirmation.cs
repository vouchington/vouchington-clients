using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.ApplicationModel;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App;

public sealed class MauiAccountChangeConfirmation(IServiceProvider services) : IAccountChangeConfirmation, IDisposable
{
  private readonly QueuedAccountChangeConfirmation queue = new();

  public Task<AccountChangeProof> ConfirmAsync(
      UiMessageKey? description = null, CancellationToken cancellationToken = default) =>
      queue.ConfirmAsync(CaptureBinding, bound => PresentAsync(bound, description, cancellationToken),
          cancellationToken);

  public Func<bool> PinSession() => QueuedAccountChangeConfirmation.PinSession(CaptureBinding);

  private async Task<AccountChangeProof> PresentAsync(
      Func<string?> captureBinding, UiMessageKey? description, CancellationToken cancellationToken)
  {
    FreshAccountConfirmationViewModel? model = null;
    NavigationPage? modal = null;
    INavigation? navigation = null;
    try
    {
      return await MainThread.InvokeOnMainThreadAsync(async () =>
      {
        var session = services.GetRequiredService<ISessionStore>();
        // Throws before anything is shown when the account changed on the way to the main thread.
        model = new FreshAccountConfirmationViewModel(services.GetRequiredService<IFreshAccountProofService>(),
            captureBinding, session, services.GetRequiredService<IUiLocalization>(),
            services.GetRequiredService<IUiLocaleController>(), description: description,
            cancellationToken: cancellationToken);
        modal = new NavigationPage(new FreshAccountConfirmationPage(model));
        navigation = Application.Current?.Windows.FirstOrDefault()?.Page?.Navigation
            ?? throw new OperationCanceledException();
        await navigation.PushModalAsync(modal).ConfigureAwait(true);
        _ = model.InitializeAsync();
        return await model.Completion.WaitAsync(cancellationToken).ConfigureAwait(true);
      }).ConfigureAwait(false);
    }
    finally
    {
      try
      {
        await MainThread.InvokeOnMainThreadAsync(async () =>
        {
          model?.Cancel();
          if (modal is not null && navigation?.ModalStack.LastOrDefault() == modal)
            await navigation.PopModalAsync().ConfigureAwait(true);
        }).ConfigureAwait(false);
      }
      finally
      {
        model?.Dispose();
      }
    }
  }

  private string? CaptureBinding() => AccountChangeSessionBinding.Capture(
      services.GetRequiredService<ISessionStore>(), services.GetRequiredService<SessionCookieJar>(),
      services.GetRequiredService<AppConfig>().ApiBaseUrl);

  public void Dispose() => queue.Dispose();
}
