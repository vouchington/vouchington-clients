using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Api;

namespace Voucha.Client.App.Pages;

public partial class OmnisearchPage
{
  private readonly IProductSurfaceAnalytics? analytics;

  private Task SelectTab(Func<CancellationToken, Task> select)
  {
    var previous = viewModel.SelectedTab;
    var load = select(CancellationToken.None);
    if (viewModel.SupportsWebSearchNavigation && viewModel.SelectedTab is { } tab && previous != tab)
    {
      analytics?.RecordFilter(ReaderFilter.Command(tab));
    }
    return load;
  }

  private async void OnSearchButtonPressed(object? sender, EventArgs e)
  {
    if (sender is Button) await SelectTab(viewModel.SearchAsync);
    else await viewModel.SearchAsync();
  }

  private async void OnSearchGroupClicked(object? sender, EventArgs e)
  {
    if (sender is not Button { CommandParameter: CombinedSearchGroup group }) return;
    await SelectTab(token => viewModel.SearchGroupAsync(group, token));
  }

  private async void OnDomainsSectionClicked(object? sender, EventArgs e) => await SelectTab(viewModel.LoadDomainsAsync);

  private async void OnUrlsSectionClicked(object? sender, EventArgs e) => await viewModel.LoadUrlsAsync();

  private async void OnWebSearchClicked(object? sender, EventArgs e) => await viewModel.SearchWebAsync();

  private async void OnWebPageClicked(object? sender, EventArgs e) => await viewModel.MoreWebResultsAsync();
}
