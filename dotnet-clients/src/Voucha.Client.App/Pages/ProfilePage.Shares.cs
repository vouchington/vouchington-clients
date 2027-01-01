using Voucha.Client.Core.Profiles;

namespace Voucha.Client.App.Pages;

public partial class ProfilePage
{
  private async void OnDeleteShareClicked(object? sender, EventArgs e)
  {
    if (sender is Button { CommandParameter: ProfileShareRow row })
      await RunProfileActionAsync(() => viewModel.DeleteShareAsync(row));
  }
}
