using System.Reflection;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;

namespace Voucha.Client.App.Tests;

/// <summary>A moderator's community with empty lists. Page tests override the calls they care about.</summary>
public class CommunityServiceProxy : DispatchProxy
{
  protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
  {
    nameof(ICommunitiesService.FetchDetailAsync) => Task.FromResult(Detail()),
    nameof(ICommunitiesService.FetchMembersAsync) => Task.FromResult(new CommunityMembersResponse([], EmptyPage(),
        new Dictionary<string, CommunityMember>(), new Dictionary<string, PublicUser>())),
    nameof(ICommunitiesService.FetchPostsAsync) => Task.FromResult(new CommunityPostsResponse([], EmptyPage(),
        new Dictionary<string, Post>(), new Dictionary<string, PostMetrics>(), new Dictionary<string, EntityReference>())),
    nameof(ICommunitiesService.FetchListItemCountsAsync) => Task.FromResult(new CommunityListItemCountsResponse(0, 0, 0, 0, 0)),
    nameof(ICommunitiesService.FetchModeratorStatsAsync) => Task.FromResult(new CommunityModeratorStatsResponse(30, [], new Dictionary<string, PublicUser>())),
    nameof(ICommunitiesService.FetchModerationQueuePageAsync) => Task.FromResult(new CommunityModerationQueueResponse([], EmptyPage(), "moderator")),
    nameof(ICommunitiesService.FetchPendingReportsPageAsync) => Task.FromResult(new CommunityPendingReportsResponse([], EmptyPage())),
    nameof(ICommunitiesService.FetchModlogAsync) or nameof(ICommunitiesService.FetchModlogPageAsync) => Task.FromResult(new ModlogResponse(
        [], EmptyPage(), new Dictionary<string, ModeratorActionView>(), new Dictionary<string, PublicUser>())),
    _ => throw new InvalidOperationException($"Unexpected service call: {targetMethod?.Name}"),
  };

  private static PageInfo EmptyPage() => new(null, false, null);

  private static CommunityResponse Detail()
  {
    var community = JsonSerializer.Deserialize<Community>("""
        {"id":"community-1","name":"Community","slug":"community-1","visibility":"public",
        "member_roster_visibility":"members","should_allow_review_posts":true,
        "should_allow_experience_posts":true,"created_by_id":"moderator-1",
        "created_at":"2026-07-01T00:00:00Z","updated_at":"2026-07-01T00:00:00Z"}
        """, VouchaApiJson.Options)!;
    return new CommunityResponse(community, null, new CommunityMetrics("community-1", 1, 0),
        new CommunityMember("membership-1", "community-1", "moderator-1", "moderator"), false);
  }
}
