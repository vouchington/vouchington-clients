using Voucha.Client.Core.Analytics;

namespace Voucha.Client.App.Pages;

public partial class ProfilePage
{
  private async void OnTimeRangeSelected(object? sender, string value)
  {
    if (value != viewModel.TimeRange.RequestValue) serviceProvider.RecordFilter(ReaderFilter.PostRange(value));
    await viewModel.SelectTimeRangeAsync(value).ConfigureAwait(true);
  }
}
