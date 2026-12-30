namespace Voucha.Client.App.Pages;

public partial class OmnisearchPage
{
  private async void OnWebSearchClicked(object? sender, EventArgs e) => await viewModel.SearchWebAsync();

  private async void OnWebPageClicked(object? sender, EventArgs e) => await viewModel.MoreWebResultsAsync();
}
