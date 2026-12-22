namespace Voucha.Client.Core.Topics;

/// <summary>One localized group of followed people who left a signal on the topic.</summary>
public sealed record TopicFollowVoteGroup(
    string Title,
    string CountLabel,
    IReadOnlyList<TopicFollowerRow> Users,
    string EmptyText,
    string? OverflowLabel)
{
  public bool IsEmpty => Users.Count == 0;

  public bool HasOverflow => OverflowLabel is not null;
}
