using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Communities;

namespace Voucha.Client.App.Pages;

public sealed partial class CommunityActionPage
{
  public CommunityActionKind Kind => viewModel.Kind;

  public void SetContext(string? communitySlug = null, string? inviteCode = null)
  {
    viewModel.DismissInviteCode();
    if (!string.IsNullOrWhiteSpace(communitySlug))
    {
      communitySlugEntry.Text = communitySlug;
      viewModel.CommunitySlug = communitySlug;
    }

    if (!string.IsNullOrWhiteSpace(inviteCode))
    {
      codeEntry.Text = inviteCode;
      viewModel.Code = inviteCode;
    }

    Render();
  }

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    if (Kind is CommunityActionKind.Invite or CommunityActionKind.RedeemInvite && sessionStore is not null)
    {
      if (invitationViewer != sessionStore.Current.Identity?.Id) viewModel.ResetInvitation();
      invitationVisible = true;
      invitationViewer = sessionStore.Current.Identity?.Id;
      sessionStore.SessionChanged += InvitationSessionChanged;
    }
    if (Kind == CommunityActionKind.RedeemInvite)
    {
      await PreviewInvitationAsync().ConfigureAwait(true);
      return;
    }
    await LoadApplicationQuestionsAsync().ConfigureAwait(true);
  }

  protected override void OnDisappearing()
  {
    viewModel.DismissInviteCode();
    invitationVisible = false;
    if (sessionStore is not null) sessionStore.SessionChanged -= InvitationSessionChanged;
    viewModel.ResetInvitation(keepCompletedDecision: invitationViewer is not null);
    base.OnDisappearing();
  }

  [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Native page load failures are displayed in page state.")]
  private async Task LoadApplicationQuestionsAsync()
  {
    try
    {
      viewModel.CommunitySlug = communitySlugEntry.Text ?? string.Empty;
      await viewModel.LoadApplicationQuestionsAsync().ConfigureAwait(true);
      Render();
    }
    catch (Exception ex)
    {
      errorLabel.Text = ex.Message;
      errorLabel.IsVisible = true;
    }
  }
}
