using Microsoft.Extensions.DependencyInjection;
using Voucha.Client.App.Controls;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Bookmarks;
using Voucha.Client.Core.ExperienceSeries;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

public sealed partial class BookmarkCollectionPage
{
  private ExperienceSeriesRelationshipsViewModel? series;

  // As on the web, followed and subscribed series are managed above the followed posts.
  private void ShowSeriesManagement(BookmarkCollectionRouteContext context)
  {
    series?.Dispose();
    series = context.Path == "/my/posts/following"
        ? new ExperienceSeriesRelationshipsViewModel(
            serviceProvider.GetRequiredService<VouchaApiClient>(),
            serviceProvider.GetRequiredService<ISessionStore>(),
            serviceProvider.GetRequiredService<IUiLocalization>(),
            serviceProvider.GetRequiredService<IUiLocaleController>())
        : null;
    rows.Header = series is null ? null : new ExperienceSeriesRelationshipsView(series);
  }

  private Task LoadSeriesManagementAsync() =>
      series is { } model ? PageLoadGuard.RunAsync(() => model.LoadAsync()) : Task.CompletedTask;
}
