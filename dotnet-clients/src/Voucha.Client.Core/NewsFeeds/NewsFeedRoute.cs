namespace Voucha.Client.Core.NewsFeeds;

public static class NewsFeedRoute
{
  /// <summary>The scope a link opens, or null when the link leaves the screen's scope alone.</summary>
  public static NewsFeedScope? ScopeFromPath(NewsFeedKind kind, string? path) => (kind, path) switch
  {
    (NewsFeedKind.News, "/feed/news") => NewsFeedScope.YourFeed,
    (NewsFeedKind.News, "/feed/news/communities") => NewsFeedScope.CommunitiesFeed,
    (NewsFeedKind.News, "/feed/news/friends") => NewsFeedScope.PeopleFeed,
    (NewsFeedKind.News, "/feed/news/topics") => NewsFeedScope.TopicsFeed,
    (NewsFeedKind.Podcasts, "/feed/podcasts") => NewsFeedScope.YourPodcasts,
    (NewsFeedKind.Podcasts, "/feed/podcasts/friends") => NewsFeedScope.PeoplePodcasts,
    (NewsFeedKind.Podcasts, "/feed/podcasts/sources") => NewsFeedScope.YourPodcastSources,
    (NewsFeedKind.Podcasts, "/feed/podcasts/topics") => NewsFeedScope.TopicsPodcasts,
    (NewsFeedKind.Podcasts, "/podcast-episodes") => NewsFeedScope.AllPodcasts,
    (NewsFeedKind.Podcasts, "/podcasts") => NewsFeedScope.AllPodcastSources,
    (NewsFeedKind.Podcasts, "/my/podcasts") => NewsFeedScope.YourPodcastSources,
    (NewsFeedKind.Videos, "/feed/videos") => NewsFeedScope.YourVideos,
    (NewsFeedKind.Videos, "/feed/videos/friends") => NewsFeedScope.PeopleVideos,
    (NewsFeedKind.Videos, "/feed/videos/sources") => NewsFeedScope.YourVideoSources,
    (NewsFeedKind.Videos, "/feed/videos/topics") => NewsFeedScope.TopicsVideos,
    (NewsFeedKind.Videos, "/videos") => NewsFeedScope.AllVideos,
    (NewsFeedKind.Videos, "/channels") => NewsFeedScope.AllVideoSources,
    (NewsFeedKind.Videos, "/my/channels") => NewsFeedScope.YourVideoSources,
    _ => null,
  };
}
