using Microsoft.Maui.Controls;
using Voucha.Client.Core.FeatureFlags;

namespace Voucha.Client.App.Pages;

public partial class SettingsPage
{
  private FeatureFlagState? fediverseFlags;

  private void AttachFediverseObservers(FeatureFlagState flags)
  {
    if (fediverseFlags is not null) return;
    fediverseFlags = flags;
    flags.Changed += OnFediverseAccessChanged;
    sessionStore.SessionChanged += OnFediverseAccessChanged;
    viewModel.Fediverse.Refresh();
  }

  private void DetachFediverseObservers()
  {
    if (fediverseFlags is null) return;
    fediverseFlags.Changed -= OnFediverseAccessChanged;
    sessionStore.SessionChanged -= OnFediverseAccessChanged;
    fediverseFlags = null;
  }

  private void OnFediverseAccessChanged(object? sender, EventArgs args) =>
      Dispatcher.Dispatch(viewModel.Fediverse.Refresh);

  private async void OnFediverseToggled(object? sender, ToggledEventArgs args)
  {
    if (sender is not Switch control || control.BindingContext is not Core.Settings.SettingsViewModel model ||
        args.Value != control.IsToggled || args.Value == model.Fediverse.Sharing) return;
    await model.Fediverse.SaveAsync(args.Value).ConfigureAwait(true);
    model.Fediverse.Refresh();
  }
}
