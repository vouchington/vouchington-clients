using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Lists;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Navigation;

namespace Voucha.Client.App;

public sealed partial class AppShell
{
  private Task? TryOpenListRouteAsync(NativeDeepLinkResolution resolution)
  {
    if (resolution.DestinationId != NativeRouteDestinationId.Lists ||
        resolution.Match is not { Template: "/list/:id" } match ||
        match.Param("id") is not { Length: > 0 } id) return null;

    return Navigation.PushAsync(new ListsPage(
        new ListsViewModel(
            serviceProvider.GetRequiredService<VouchaApiClient>(),
            localization,
            serviceProvider.GetRequiredService<IUiLocaleController>(),
            publicListId: id),
        serviceProvider.GetRequiredService<ISessionStore>()));
  }
}
