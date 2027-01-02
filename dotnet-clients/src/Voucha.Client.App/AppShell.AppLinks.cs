using Voucha.Client.App.Pages;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Fediverse;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Api;

namespace Voucha.Client.App;

public sealed partial class AppShell
{
  private Task HandleOrdinaryAppLinkAsync(Uri url)
  {
    if (url.Scheme.Equals("voucha", StringComparison.OrdinalIgnoreCase) &&
        url.Host.Equals("auth", StringComparison.OrdinalIgnoreCase) &&
        url.AbsolutePath == "/oauth/callback")
    {
      return HandleOAuthCallbackAsync(url);
    }

    if (url.Scheme.Equals("voucha", StringComparison.OrdinalIgnoreCase) &&
        url.Host == "auth" && url.AbsolutePath == "/bluesky/callback")
    {
      return HandleBlueskyCallbackAsync(url);
    }

    if (serviceProvider.GetRequiredService<AppleSignInCallbackStore>().TryComplete(url))
    {
      return Task.CompletedTask;
    }

    var resolution = NativeDeepLinkResolver.Resolve(url, viewerProvider.CurrentViewer);
    if (resolution.ShouldShowSignIn)
    {
      serviceProvider.GetRequiredService<AuthLinkPrefillStore>().Set(new AuthLinkPrefill(
          resolution.Match?.QueryValue("emailAddress"),
          resolution.Match?.QueryValue("otp")));
      return OpenSessionAsync();
    }

    if (resolution.ShouldQueueUntilAuthenticated)
    {
      lock (pendingAuthenticatedUrlsGate) pendingAuthenticatedUrls.Enqueue(url);
      return OpenSessionAsync();
    }

    if (ShouldQueueUntilFeatureFlagsHydrate(resolution))
    {
      lock (pendingFeatureFlagUrlsGate) pendingFeatureFlagUrls.Enqueue(url);
      return Task.CompletedTask;
    }

    if (!resolution.CanNavigate || resolution.IntentId is not { } intentId)
    {
      return Task.CompletedTask;
    }

    if (MembershipPlansPage.TryOpenAsync(resolution, Navigation, () => serviceProvider.GetRequiredService<VouchaApiClient>()) is { } plansRoute)
    {
      return plansRoute;
    }

    if (TryOpenHouseholdRouteAsync(resolution) is { } householdRoute)
    {
      return householdRoute;
    }
    if (TryOpenCopyrightNoticesRouteAsync(resolution) is { } copyrightRoute)
    {
      return copyrightRoute;
    }
    if (TryOpenPaymentCardsRouteAsync(resolution) is { } paymentCardsRoute)
    {
      return paymentCardsRoute;
    }
    if (TryOpenPointValuationsRouteAsync(resolution) is { } pointValuationsRoute)
    {
      return pointValuationsRoute;
    }
    if (TryOpenSpendingCategoriesRouteAsync(resolution) is { } spendingCategoriesRoute)
    {
      return spendingCategoriesRoute;
    }

    if (TryOpenRewardsProgramStatusesRouteAsync(resolution) is { } rewardsProgramStatusesRoute)
    {
      return rewardsProgramStatusesRoute;
    }

    SetWebSearchRouteContext(resolution);
    SetReferralLinksRouteContext(resolution);
    if (TryOpenFocusedRssFeedItemRouteAsync(resolution) is { } focusedItemRoute)
    {
      return focusedItemRoute;
    }
    if (TryOpenUsersBrowseRouteAsync(resolution) is { } usersBrowseRoute)
    {
      return usersBrowseRoute;
    }
    if (TryOpenFriendsRouteAsync(resolution) is { } friendsRoute)
    {
      return friendsRoute;
    }

    if (TryOpenPublicLandingPageRouteAsync(resolution) is { } publicLandingRoute) return publicLandingRoute;

    if (intentId == LandingPagesRoute)
    {
      return LandingPagesDeepLinkPolicy.TryGetOwnerManagementSlug(resolution, out var slug)
          ? OpenIntentAsync(intentId, slug)
          : OpenRouteAsync(LandingPagesInfoRoute);
    }

    if (TryOpenBookmarkRouteAsync(resolution) is { } bookmarkRoute)
    {
      return bookmarkRoute;
    }

    if (TryOpenTagManagementRouteAsync(resolution) is { } tagRoute)
    {
      return tagRoute;
    }

    if (TryOpenPostRouteAsync(resolution) is { } postRoute)
    {
      return postRoute;
    }

    var directRoute = TryOpenListRouteAsync(resolution)
        ?? TryOpenTopicRouteAsync(resolution)
        ?? TryOpenCommunityRouteAsync(resolution)
        ?? TryOpenUserAdminRouteAsync(resolution)
        ?? TryOpenUserProfileRouteAsync(resolution);
    if (directRoute is not null) return directRoute;

    return OpenIntentAsync(intentId, match: resolution.Match);
  }

  private async Task HandleBlueskyCallbackAsync(Uri url)
  {
    if (await serviceProvider.GetRequiredService<NativeBlueskyLinkCoordinator>()
        .HandleCallbackAsync(url).ConfigureAwait(true))
    {
      await OpenIntentAsync(NavigationCatalog.SettingsIntentId).ConfigureAwait(true);
    }
  }

  private async Task HandleOAuthCallbackAsync(Uri url)
  {
    var coordinator = serviceProvider.GetRequiredService<NativeOAuthAuthorizationCoordinator>();
    var outcome = await coordinator.HandleCallbackAsync(url).ConfigureAwait(true);
    if (!outcome.Handled) return;
    if (outcome.Purpose == OAuthAuthorizationPurpose.Connect)
    {
      await OpenIntentAsync(NavigationCatalog.SettingsIntentId).ConfigureAwait(true);
    }
    else
    {
      await OpenSessionAsync().ConfigureAwait(true);
    }
  }

  private bool ShouldQueueUntilFeatureFlagsHydrate(NativeDeepLinkResolution resolution) =>
      resolution.Status == NativeDeepLinkStatus.Included &&
      resolution.IntentId == "fediverse" &&
      !resolution.IsVisible &&
      viewerProvider.CurrentViewer.FeatureFlags is null;
}
