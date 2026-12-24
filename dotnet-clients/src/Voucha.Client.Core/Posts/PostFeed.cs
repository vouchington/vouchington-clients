using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

/// <summary>One way to split the post feed. Following is the unfiltered feed.</summary>
public sealed record PostFeed(string FeedType, UiMessageKey LabelKey)
{
  public static PostFeed Following { get; } = new("any", UiMessageKey.ExtractedLibFeedRouteConfigDataFollowing344b4271);

  public static PostFeed People { get; } = new("follow_users", UiMessageKey.ExtractedLibFeedRouteConfigDataPeople7db20897);

  public static PostFeed Communities { get; } = new("follow_communities", UiMessageKey.NativeDotnetCsharpCommunitiesCommunities);

  public static PostFeed Topics { get; } = new("follow_topics", UiMessageKey.NativeSwiftNavigationTitlesTopics);

  /// <summary>The switcher's options, in the web's order.</summary>
  public static IReadOnlyList<PostFeed> All { get; } = [Following, People, Communities, Topics];

  /// <summary>The feed a link opens. Every other post feed path is the unfiltered feed.</summary>
  public static PostFeed FromPath(string? path) => path switch
  {
    "/feed/posts/friends" => People,
    "/feed/posts/communities" => Communities,
    "/feed/posts/topics" => Topics,
    _ => Following,
  };
}
