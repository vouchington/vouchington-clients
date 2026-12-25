using Voucha.Client.Core.Api;
using Voucha.Client.Core.Topics;

namespace Voucha.Client.Core.Navigation;

/// <summary>A topic subroute. The Experiences one has its own page instead of a posts request.</summary>
public sealed record TopicPostsRoute(string TopicIdOrSlug, string Section)
{
  public static TopicPostsRoute? FromResolution(NativeDeepLinkResolution resolution)
  {
    ArgumentNullException.ThrowIfNull(resolution);
    if (resolution.DestinationId is not (NativeRouteDestinationId.TopicDetail or NativeRouteDestinationId.SourceDetail) ||
        resolution.Match is not { } match || match.Param("idOrSlug", "id") is not { Length: > 0 } topic)
      return null;
    var section = match.Template.Split('/').Last();
    return section is "posts" or "discussions" or "reviews" or "experiences"
        ? new(topic, section) : null;
  }

  public async Task<FetchPostsRequest> ResolveRequestAsync(
      ITopicsService topics, bool isAuthenticated = false, CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(topics);
    var response = await topics.FetchTopicAsync(TopicIdOrSlug, cancellationToken).ConfigureAwait(false);
    return RequestForTopic(response.Topic.Id, isAuthenticated);
  }

  public FetchPostsRequest RequestForTopic(string topicId, bool isAuthenticated = false)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(topicId);
    var sort = isAuthenticated ? "following_new" : "new";
    return Section switch
    {
      "posts" or "discussions" => new(Topics: topicId, Sort: sort),
      "reviews" => new(PostTypes: "review", ReviewTopic: topicId, Sort: sort),
      _ => throw new InvalidOperationException("Unsupported topic post section."),
    };
  }
}
