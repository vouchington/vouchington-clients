using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Topics;

namespace Voucha.Client.App;

public sealed partial class AppShell
{
  private PostsPage CreatePostsPage(NativeRouteMatch? match)
  {
    var page = serviceProvider.GetRequiredService<PostsPage>();
    if (PostBrowseRoute.FromMatch(match) is { } scope) page.ConfigureBrowseScope(scope);
    else if (IsPostFeedRoute(match)) page.ConfigureFeed(PostFeed.FromPath(match?.Path));
    return page;
  }

  /// <summary>Applies a post route to an already-open Posts page; returns true when the match must be stored.</summary>
  private async Task<bool> TryStorePostsRouteMatchAsync(NativeRouteMatch? match)
  {
    var scope = PostBrowseRoute.FromMatch(match);
    var isFeed = IsPostFeedRoute(match);
    if (scope is null && !isFeed) return true;
    foreach (var page in EnumerateShellContentPages("posts"))
    {
      if (page is PostsPage postsPage)
      {
        await (scope is null ? postsPage.ApplyFeedModeAsync(PostFeed.FromPath(match?.Path)) : postsPage.ApplyBrowseScopeAsync(scope)).ConfigureAwait(true);
        return false;
      }
    }
    return true;
  }

  private static bool IsPostFeedRoute(NativeRouteMatch? match) =>
      match?.Path.StartsWith("/feed", StringComparison.Ordinal) == true;

  private async Task OpenTopicPostsAsync(TopicPostsRoute route)
  {
    if (route.Section == "experiences")
    {
      await Navigation.PushAsync(CreateTopicExperiencesPage(route.TopicIdOrSlug)).ConfigureAwait(true);
      return;
    }
    var scope = await route.ResolveRequestAsync(
        serviceProvider.GetRequiredService<ITopicsService>(),
        serviceProvider.GetRequiredService<ISessionStore>().Current.IsAuthenticated).ConfigureAwait(true);
    var page = serviceProvider.GetRequiredService<PostsPage>();
    page.ConfigureBrowseScope(scope, topicScope: true);
    await Navigation.PushAsync(page).ConfigureAwait(true);
  }

  private TopicExperiencesPage CreateTopicExperiencesPage(string topicIdOrSlug) =>
      new(
          new TopicExperiencesViewModel(
              serviceProvider.GetRequiredService<VouchaApiClient>(),
              serviceProvider.GetRequiredService<IUiLocalization>(),
              serviceProvider.GetRequiredService<IUiLocaleController>()),
          serviceProvider.GetRequiredService<ISessionStore>(),
          topicIdOrSlug,
          path => OpenNativePathAsync(path),
          serviceProvider.GetRequiredService<Core.Analytics.IProductSurfaceAnalytics>());
}
