using Voucha.Client.Core.Api;
using Voucha.Client.Core.Households;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

public partial class HouseholdInvitationsPage : ContentPage
{
  private readonly HouseholdInvitationsViewModel viewModel;

  public HouseholdInvitationsPage(HouseholdInvitationsViewModel viewModel)
  {
    InitializeComponent();
    this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    BindingContext = viewModel;
  }

  internal void SetHouseholdReload(Func<Task> reload) =>
      viewModel.ReloadHouseholdsAsync = () => PageLoadGuard.RunAsync(reload);

  public void ConfigureSent(string householdId)
  {
    viewModel.ConfigureSent(householdId);
    SetDynamicResource(TitleProperty, UiMessageKey.SettingsHouseholdInvitationsSentTitle.Value);
  }

  protected override async void OnAppearing()
  {
    base.OnAppearing();
    await PageLoadGuard.RunAsync(() => viewModel.LoadAsync());
  }

  protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
  {
    base.OnNavigatedFrom(args);
    // The view model is created per page outside the root container, so the page owns its lifetime.
    if (args.NavigationType is NavigationType.Pop or NavigationType.PopToRoot or NavigationType.Remove)
      viewModel.Dispose();
  }

  private async void OnLoadMoreClicked(object? sender, EventArgs e) => await viewModel.LoadMoreAsync();

  private async void OnSendClicked(object? sender, EventArgs e)
  {
    var username = UsernameEntry.Text;
    var relationship = RelationshipEntry.Text;
    if (await viewModel.SendAsync(username ?? string.Empty, relationship)
        && UsernameEntry.Text == username && RelationshipEntry.Text == relationship)
    {
      UsernameEntry.Text = string.Empty;
      RelationshipEntry.Text = string.Empty;
    }
  }

  private async void OnRevokeClicked(object? sender, EventArgs e)
  {
    if (sender is Button { CommandParameter: HouseholdInvitation invitation }) await viewModel.RevokeAsync(invitation);
  }

  private async void OnAcceptClicked(object? sender, EventArgs e)
  {
    if (sender is Button { CommandParameter: HouseholdInvitation invitation }) await viewModel.AcceptAsync(invitation);
  }

  private async void OnDeclineClicked(object? sender, EventArgs e)
  {
    if (sender is Button { CommandParameter: HouseholdInvitation invitation }) await viewModel.DeclineAsync(invitation);
  }
}
