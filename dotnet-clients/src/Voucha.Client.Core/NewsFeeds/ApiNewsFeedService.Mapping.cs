using Voucha.Client.Core.Api;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.NewsFeeds;

public sealed partial class ApiNewsFeedService
{
  private NewsFeedItem[] MapItems(
      RssFeedItemsFeedResponse response,
      NewsFeedItemKind kind) =>
      AttachStoryPreviews(response, response.Results
          .Select(reference => (
              Delivery: reference,
              ItemId: reference.EntityId ?? reference.Id,
              DeliveryId: reference.Id ?? reference.EntityId,
              StoryId: reference.DeliveryType == "share" ? null : reference.StoryId))
          .Where(reference =>
              reference.ItemId is { } itemId &&
              response.RssFeedItems.ContainsKey(itemId))
          .Select(reference => MapItem(
              response.RssFeedItems[reference.ItemId!],
              response.RssFeedItemElections,
              response.ElectionVotes,
              response.Bookmarks,
              kind,
              response.RssFeedItemThumbnailUrl,
              response.RssFeedItemEmbeds,
              reference.StoryId,
              response.StoryPostIds,
              reference.DeliveryId) with
          {
            HackerNewsReferences = response.RssFeedItemHackerNewsReferences?.GetValueOrDefault(reference.ItemId!),
            InlineText = kind == NewsFeedItemKind.Article ? FeedDescriptionText.FromHtml(response.RssFeedItemContentHtml?.GetValueOrDefault(reference.ItemId!)) : null,
            Share = ShareFrom(response, reference.Delivery),
          })
          .ToArray());

  private static FeedShare? ShareFrom(RssFeedItemsFeedResponse response, EntityReference delivery)
  {
    var user = delivery.SharedById is { } id ? response.Users?.GetValueOrDefault(id) : null;
    return FeedShare.From(delivery, user?.Id, user?.Username);
  }

  private NewsFeedItem MapItem(
      RssFeedItem item,
      IReadOnlyDictionary<string, RssFeedItemElection>? elections,
      IReadOnlyDictionary<string, ElectionVote>? votes,
      IReadOnlyDictionary<string, BookmarkPredicates>? bookmarks,
      NewsFeedItemKind kind,
      IReadOnlyDictionary<string, string>? thumbnailUrls,
      IReadOnlyDictionary<string, UrlEmbed>? embeds,
      string? storyId,
      IReadOnlyDictionary<string, string>? storyPostIds,
      string? deliveryId = null)
  {
    var title = item.Data?.Title
        ?? localization.Localize(UiMessageKey.NativeDotnetNewsFeedsUntitled);
    var source = item.RssFeed?.Title
        ?? localization.Localize(UiMessageKey.NativeDotnetNewsFeedsNews);
    var summary = FeedDescriptionText.Plain(item.Data?.Description) ?? string.Empty;
    var embed = embeds?.GetValueOrDefault(item.Id);
    var thumbnail = thumbnailUrls?.GetValueOrDefault(item.Id);
    var mediaUrl = Uri.TryCreate(embed?.EnclosureUrl, UriKind.Absolute, out var enclosure)
        && enclosure.Scheme is "http" or "https" ? NormalizeMediaUrl(enclosure) : null;
    RssFeedItemElection? election = null;
    elections?.TryGetValue(item.Id, out election);

    ElectionVote? vote = null;
    votes?.TryGetValue(item.Id, out vote);
    string? storyPostId = null;
    if (storyId is not null)
    {
      storyPostIds?.TryGetValue(storyId, out storyPostId);
      if (storyPostId is null)
      {
        fallbackStoryDiscussionPostIds.TryGetValue(storyId, out storyPostId);
      }
    }
    return new NewsFeedItem(
        item.Id,
        title,
        source,
        summary,
        item.Url?.Url,
        item.PublishedAt,
        kind,
        IsRead: BookmarkSidecar.IsActive(bookmarks, item.Id, BookmarkPredicate.Read),
        IsSaved: BookmarkSidecar.IsActive(bookmarks, item.Id, BookmarkPredicate.Save),
        IsHidden: BookmarkSidecar.IsActive(bookmarks, item.Id, BookmarkPredicate.Hide),
        VoteScoreNet: election?.VotesScoreNet,
        VoteCountUp: election?.VotesCountUp,
        VoteCountDown: election?.VotesCountDown,
        CurrentVoteChoice: vote?.Choice,
        MediaUrl: mediaUrl,
        ThumbnailUrl: Uri.TryCreate(thumbnail, UriKind.RelativeOrAbsolute, out var image) ? image : null,
        ProtocolMediaType: item.MediaType ?? embed?.MediaType ?? embed?.EnclosureType,
        VideoPlatform: embed?.VideoPlatform ?? item.Data?.VideoPlatform,
        VideoId: embed?.VideoId,
        DurationSeconds: embed?.DurationSeconds is >= 0 and <= int.MaxValue ? (int)embed.DurationSeconds : null,
        StoryId: storyId,
        StoryPostId: storyPostId,
        EmbedPreview: UrlEmbedPreviews.From(embed),
        Localization: localization,
        DeliveryId: deliveryId);
  }
}
