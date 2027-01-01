using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.NewsFeeds;

public sealed partial class ApiNewsFeedService : IRssFeedItemDetailService
{
  public async Task<RssFeedItemDetail> FetchAsync(
      string itemId,
      NewsFeedItemKind kind,
      CancellationToken cancellationToken = default)
  {
    var response = await client.FetchRssFeedItemAsync(itemId, cancellationToken).ConfigureAwait(false);
    var elections = response.RssFeedItemElection is null
        ? null
        : new Dictionary<string, RssFeedItemElection>(StringComparer.Ordinal)
        {
          [response.RssFeedItem.Id] = response.RssFeedItemElection,
        };
    var votes = response.ElectionVote is null
        ? null
        : new Dictionary<string, ElectionVote>(StringComparer.Ordinal)
        {
          [response.RssFeedItem.Id] = response.ElectionVote,
        };
    var item = MapItem(
        response.RssFeedItem,
        elections,
        votes,
        response.Bookmarks,
        kind,
        response.RssFeedItemThumbnailUrl,
        response.RssFeedItemEmbeds,
        null,
        null);
    if (kind == NewsFeedItemKind.Automatic)
    {
      var media = item with { Kind = NewsFeedItemKind.Media };
      item = media.IsAudioMedia || media.IsVideoMedia ? media : item with { Kind = NewsFeedItemKind.Article };
    }
    return new(item with { HackerNewsReferences = response.RssFeedItemHackerNewsReferences?.GetValueOrDefault(item.Id) }, response.ContentHtml);
  }
}
