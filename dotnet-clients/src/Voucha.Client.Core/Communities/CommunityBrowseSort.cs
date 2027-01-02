namespace Voucha.Client.Core.Communities;

public enum CommunityBrowseSort
{
  Discovery,
  Members,
  Name,
}

internal static class CommunityBrowseSortValues
{
  internal static string ApiValue(this CommunityBrowseSort sort) => sort switch
  {
    CommunityBrowseSort.Discovery => "discovery",
    CommunityBrowseSort.Members => "members",
    CommunityBrowseSort.Name => "name",
    _ => throw new ArgumentOutOfRangeException(nameof(sort)),
  };
}
