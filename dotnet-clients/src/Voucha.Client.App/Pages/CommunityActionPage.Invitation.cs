using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

public sealed partial class CommunityActionPage
{
  private readonly ISessionStore? sessionStore;
  private readonly Label invitationMessage = new() { AutomationId = "community-invitation-message" };
  private readonly Button reloadInvitation = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeCommonRetry);
  private readonly Button declineInvitation = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.SettingsHouseholdInvitationsDecline);
  private bool invitationVisible;
  private string? invitationViewer;
  private bool CurrentViewer => sessionStore is null ||
      (invitationVisible && invitationViewer is not null && sessionStore.Current.Identity?.Id == invitationViewer);

  private void InvitationSessionChanged(object? sender, SessionChangedEventArgs args) =>
      Dispatcher.Dispatch(() =>
      {
        if (invitationVisible && invitationViewer != sessionStore?.Current.Identity?.Id)
        {
          if (Kind == CommunityActionKind.Invite)
          {
            viewModel.DismissInviteCode();
            invitationViewer = sessionStore?.Current.Identity?.Id;
            return;
          }
          viewModel.ResetInvitation();
          _ = PreviewInvitationAsync();
        }
      });

  private async Task PreviewInvitationAsync()
  {
    invitationViewer = sessionStore?.Current.Identity?.Id;
    if (CurrentViewer) await viewModel.PreviewInvitationAsync().ConfigureAwait(true);
    Render();
  }

  private void RenderInvitation()
  {
    var invite = Kind == CommunityActionKind.RedeemInvite && CurrentViewer;
    invitationMessage.Text = invite && viewModel.InvitationMessage is { } message ? UiCopy.Resolve(message) : null;
    invitationMessage.IsVisible = invitationMessage.Text is not null;
    reloadInvitation.IsVisible = invite && viewModel.CanReloadInvitation;
    declineInvitation.IsVisible = invite && viewModel.InvitationById;
    declineInvitation.IsEnabled = viewModel.CanDecideInvitation;
    if (Kind == CommunityActionKind.RedeemInvite)
    {
      submitButton.IsEnabled = invite && viewModel.CanDecideInvitation;
      submitButton.SetDynamicResource(Button.TextProperty, UiMessageKey.NativeSwiftCommunitiesRedeemInvite.Value);
    }
  }
}
