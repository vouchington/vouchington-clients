using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  /// <summary>
  /// The queue has no link, so it is read from the pending posts until every waiting row is found.
  /// A destination read for another version of the post is left out.
  /// </summary>
  private async Task<IReadOnlyList<CommunityModerationRow>> WithLinkDestinationsAsync(
      string community,
      IReadOnlyList<CommunityModerationRow> rows,
      CancellationToken cancellationToken)
  {
    var waiting = rows.Where(row => row.PostId is not null && row.ReviewVersion is not null)
        .ToDictionary(row => row.PostId!, row => row.ReviewVersion!, StringComparer.Ordinal);
    var missing = waiting.Keys.ToHashSet(StringComparer.Ordinal);
    var destinations = new Dictionary<string, string>(StringComparer.Ordinal);
    string? after = null;
    while (missing.Count > 0)
    {
      var page = await service.FetchPendingPostDestinationsAsync(community, after, cancellationToken).ConfigureAwait(true);
      foreach (var (postId, post) in page.Posts)
      {
        if (missing.Remove(postId) && post.ReviewVersion == waiting[postId] &&
            page.PostLinkEmbeds?.GetValueOrDefault(postId)?.SourceUrl is { } url && !string.IsNullOrWhiteSpace(url))
        {
          destinations[postId] = url;
        }
      }

      if (!page.PageInfo.HasNextPage || page.PageInfo.EndCursor is null) break;
      after = page.PageInfo.EndCursor;
    }

    return rows.Select(row => row.PostId is { } id && destinations.TryGetValue(id, out var url)
        ? row with { LinkDestination = url }
        : row).ToArray();
  }
}
