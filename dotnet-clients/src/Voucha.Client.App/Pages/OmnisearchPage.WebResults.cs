using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Api;
using Tab = Voucha.Client.Core.Analytics.CommandTab;

namespace Voucha.Client.App.Pages;

public partial class OmnisearchPage
{
  private readonly IProductSurfaceAnalytics? analytics;
  private Tab? selectedTab = Tab.All;

  private void SelectTab(Tab? tab)
  {
    if (selectedTab == tab || !viewModel.SupportsWebSearchNavigation) return;
    selectedTab = tab;
    if (tab is { } value) analytics?.RecordFilter(ReaderFilter.Command(value));
  }

  private async void OnSearchButtonPressed(object? sender, EventArgs e)
  {
    if (sender is Button) SelectTab(Tab.All);
    else selectedTab = Tab.All;
    await viewModel.SearchAsync();
  }

  private async void OnSearchGroupClicked(object? sender, EventArgs e)
  {
    if (sender is not Button { CommandParameter: CombinedSearchGroup group }) return;
    if (group == CombinedSearchGroup.People && !viewModel.CanSearchPeople) return;
    SelectTab(group switch
    {
      CombinedSearchGroup.People => Tab.People,
      CombinedSearchGroup.Sources => Tab.Sources,
      CombinedSearchGroup.Lists => Tab.Lists,
      _ => throw new ArgumentOutOfRangeException(nameof(sender)),
    });
    await viewModel.SearchGroupAsync(group);
  }

  private async void OnDomainsSectionClicked(object? sender, EventArgs e)
  {
    SelectTab(Tab.Domains);
    await viewModel.LoadDomainsAsync();
  }

  private async void OnUrlsSectionClicked(object? sender, EventArgs e)
  {
    SelectTab(null);
    await viewModel.LoadUrlsAsync();
  }

  private async void OnWebSearchClicked(object? sender, EventArgs e)
  {
    SelectTab(null);
    await viewModel.SearchWebAsync();
  }

  private async void OnWebPageClicked(object? sender, EventArgs e) => await viewModel.MoreWebResultsAsync();
}
