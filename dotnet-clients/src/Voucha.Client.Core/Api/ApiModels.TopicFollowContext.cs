using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

/// <summary>Continuation pages carry empty vote groups.</summary>
public sealed record TopicFollowContextResponse(
    [property: JsonPropertyName("positive_by_following"), JsonRequired] TopicFollowVoteUsers PositiveByFollowing,
    [property: JsonPropertyName("negative_by_following"), JsonRequired] TopicFollowVoteUsers NegativeByFollowing,
    [property: JsonPropertyName("following_topic_followers"), JsonRequired]
    TopicFollowerContext FollowingTopicFollowers);

/// <summary>
/// People the viewer follows who follow the topic. <c>Total</c> is a lower bound when
/// <c>TotalIsExact</c> is false, and <c>NextCursor</c> is opaque.
/// </summary>
public sealed record TopicFollowerContext(
    [property: JsonPropertyName("total"), JsonRequired] int Total,
    [property: JsonPropertyName("total_is_exact"), JsonRequired] bool TotalIsExact,
    [property: JsonPropertyName("users"), JsonRequired] IReadOnlyList<PublicUser> Users,
    [property: JsonPropertyName("next_cursor"), JsonRequired] string? NextCursor);

/// <summary>Followed people who left one kind of signal. <c>Total</c> can exceed the people listed.</summary>
public sealed record TopicFollowVoteUsers(
    [property: JsonPropertyName("total"), JsonRequired] int Total,
    [property: JsonPropertyName("users"), JsonRequired] IReadOnlyList<PublicUser> Users);
