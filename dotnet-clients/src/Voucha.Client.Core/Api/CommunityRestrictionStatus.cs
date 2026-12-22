namespace Voucha.Client.Core.Api;

/// <summary>The two restriction lists a community exposes; the server default is <see cref="Active"/>.</summary>
public enum CommunityRestrictionStatus
{
  Active,
  Past,
}

internal static class CommunityRestrictionStatusQuery
{
  internal static string QueryValue(this CommunityRestrictionStatus status) =>
      status == CommunityRestrictionStatus.Past ? "past" : "active";
}
