using Voucha.Client.Core.Api;
using Voucha.Client.Core.Content;

namespace Voucha.Client.Core.NewsFeeds;

public sealed partial class ApiNewsFeedService : IStoryRelatedArticlesService
{
  public async Task<NewsFeedPage> GetStoryRelatedArticlesPageAsync(string storyId, string primaryItemId, string? after, CancellationToken cancellationToken = default)
  {
    var response = await client.FetchStoryPageAsync(storyId, after, primaryItemId, 25, cancellationToken).ConfigureAwait(false);
    var items = response.ItemIds.Where(id => id != primaryItemId && response.RssFeedItems.ContainsKey(id))
        .Select(id => MapItem(response.RssFeedItems[id], response.RssFeedItemElections,
            response.ElectionVotes, response.Bookmarks, NewsFeedItemKind.Article,
            response.RssFeedItemThumbnailUrl, response.RssFeedItemEmbeds, null, null) with
        { InlineText = FeedDescriptionText.FromHtml(response.RssFeedItemContentHtml?.GetValueOrDefault(id)) }).ToArray();
    return new(items, response.PageInfo, response.StoryPostIds);
  }

  private NewsFeedItem[] AttachStoryPreviews(RssFeedItemsFeedResponse response, NewsFeedItem[] items)
  {
    var previews = new Dictionary<string, StoryMemberPage?>(StringComparer.Ordinal);
    return items.Where(item =>
    {
      if (item.StoryId is not { } storyId) return true;
      if (previews.TryGetValue(storyId, out var existingPage)) return existingPage is null;
      previews[storyId] = PreviewPage(response, item);
      return true;
    }).Select(item =>
    {
      if (item.StoryId is not { } storyId || previews[storyId] is not { } page) return item;
      var peers = page.ItemIds.Where(id => id != item.Id && response.RssFeedItems.ContainsKey(id))
          .Select(id => MapItem(response.RssFeedItems[id], response.RssFeedItemElections,
              response.ElectionVotes, response.Bookmarks, NewsFeedItemKind.Article,
              response.RssFeedItemThumbnailUrl, response.RssFeedItemEmbeds, null, null) with
          {
            InlineText = FeedDescriptionText.FromHtml(response.RssFeedItemContentHtml?.GetValueOrDefault(id)),
            HackerNewsReferences = response.RssFeedItemHackerNewsReferences?.GetValueOrDefault(id)
          }).ToArray();
      return item with { StoryArticles = new(storyId, item.Id, peers, page.PageInfo, localization) };
    }).ToArray();
  }

  private static StoryMemberPage? PreviewPage(RssFeedItemsFeedResponse response, NewsFeedItem item)
  {
    if (item.StoryId is not { } storyId) return null;
    var page = response.StoryMemberPages?.GetValueOrDefault(storyId);
    if (response.StoryExpansions?.GetValueOrDefault(storyId) is { } expansion)
    {
      var ids = expansion.ItemIds.Concat(page?.ItemIds ?? []).Distinct(StringComparer.Ordinal).ToArray();
      page = new StoryMemberPage(ids, page?.PageInfo ?? new PageInfo(null, false, null));
    }
    if (page is null) return null;
    return page.PageInfo.HasNextPage || page.ItemIds.Any(id => id != item.Id && response.RssFeedItems.ContainsKey(id))
        ? page : null;
  }
}
