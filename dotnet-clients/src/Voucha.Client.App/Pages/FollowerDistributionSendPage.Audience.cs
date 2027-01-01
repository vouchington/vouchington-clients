using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

internal sealed partial class FollowerDistributionSendPage
{
  private readonly Button retryAudience = new() { AutomationId = "follower-audience-retry" };

  private async Task CheckAudienceAsync()
  {
    if (isDismissing || !state.IsCurrent || state.IsSharing || state.IsCheckingAudience) return;
    var pending = state.CheckAudienceAsync();
    Refresh();
    await pending.ConfigureAwait(true);
    Refresh();
  }

  private void RefreshAudience()
  {
    retryAudience.Text = T(UiMessageKey.NativeCommonRetry);
    retryAudience.IsVisible = share && state.IsCurrent && !state.IsCheckingAudience && state.ProfileAudience is null;
    retryAudience.IsEnabled = retryAudience.IsVisible && !isDismissing && !state.IsSharing;
    if (!share) return;
    disclosure.Text = state.IsCheckingAudience
        ? T(UiMessageKey.NativeDotnetResidualLoading)
        : FollowerDistributionActions.ActionTitle(state);
  }
}
