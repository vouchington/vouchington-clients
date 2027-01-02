using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.NewsFeeds;

/// <summary>One way to split a signed-in item feed. Following is the unfiltered feed.</summary>
public sealed record NewsItemFeed(string FeedType, UiMessageKey LabelKey)
{
  public static NewsItemFeed Following { get; } = new("any", UiMessageKey.ExtractedLibFeedRouteConfigDataFollowing344b4271);

  public static NewsItemFeed Topics { get; } = new("follow_topics", UiMessageKey.NativeSwiftNavigationTitlesTopics);

  public static NewsItemFeed People { get; } = new("follow_users", UiMessageKey.ExtractedLibFeedRouteConfigDataPeople7db20897);

  public static NewsItemFeed Communities { get; } = new("follow_communities", UiMessageKey.NativeDotnetCsharpCommunitiesCommunities);

  /// <summary>The switcher's options, in the web's order.</summary>
  private static readonly NewsItemFeed[] Media = [Following, Topics, People];
  private static readonly NewsItemFeed[] News = [.. Media, Communities];

  public static IReadOnlyList<NewsItemFeed> For(NewsFeedKind kind) => kind == NewsFeedKind.News ? News : Media;
}

public static class NewsItemFeedExtensions
{
  /// <summary>The split a signed-in item feed shows, or null for public and source scopes.</summary>
  public static NewsItemFeed? GetItemFeed(this NewsFeedScope scope) =>
      scope switch
      {
        NewsFeedScope.YourFeed or NewsFeedScope.YourPodcasts or NewsFeedScope.YourVideos => NewsItemFeed.Following,
        NewsFeedScope.TopicsFeed or NewsFeedScope.TopicsPodcasts or NewsFeedScope.TopicsVideos => NewsItemFeed.Topics,
        NewsFeedScope.CommunitiesFeed => NewsItemFeed.Communities,
        NewsFeedScope.PeopleFeed or NewsFeedScope.PeoplePodcasts or NewsFeedScope.PeopleVideos => NewsItemFeed.People,
        _ => null,
      };

  public static NewsFeedScope GetItemFeedScope(this NewsFeedKind kind, NewsItemFeed feed)
  {
    if (feed == NewsItemFeed.Following) return kind.GetAuthenticatedScope();
    if (feed == NewsItemFeed.Communities)
      return kind == NewsFeedKind.News ? NewsFeedScope.CommunitiesFeed : throw new ArgumentOutOfRangeException(nameof(feed));
    var people = feed == NewsItemFeed.People;
    return kind switch
    {
      NewsFeedKind.News => people ? NewsFeedScope.PeopleFeed : NewsFeedScope.TopicsFeed,
      NewsFeedKind.Podcasts => people ? NewsFeedScope.PeoplePodcasts : NewsFeedScope.TopicsPodcasts,
      NewsFeedKind.Videos => people ? NewsFeedScope.PeopleVideos : NewsFeedScope.TopicsVideos,
      _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown news feed kind."),
    };
  }

  /// <summary>The public scope a signed-out person sees in place of this one.</summary>
  public static NewsFeedScope GetSignedOutScope(this NewsFeedScope scope) =>
      !Enum.IsDefined(scope) ? scope
      : scope.IsSourcesScope() ? scope.GetKind().GetAllSourcesScope()
      : scope.GetKind().GetAnonymousScope();
}
