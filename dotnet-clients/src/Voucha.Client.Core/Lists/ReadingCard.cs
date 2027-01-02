using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.Core.Lists;

public sealed record ReadingCard(
    UiText Title, string? Html, string? Summary, PostRow? Post, int? Comments, bool CommentsCapped,
    RssFeedItemElection? ArticleElection, ElectionVoteChoice? ArticleChoice)
{
  internal static ReadingCard? From(
      ReadingCardEntities page, string? type, string? id, string? fallback, string? viewerId = null, bool isStaffViewer = false)
  {
    if (string.IsNullOrWhiteSpace(id) || page.Bookmarks?.GetValueOrDefault(id)?.Hide == true) return null;
    UiText TitleText(string? title) =>
        !string.IsNullOrWhiteSpace(title) ? UiText.UserContent(title) :
        !string.IsNullOrWhiteSpace(fallback) ? UiText.UserContent(fallback) :
        UiText.Localized(UiMessageKey.NativeSwiftModerationReportsReviewQueueUntitledPost);

    if (type == "post" && page.Posts?.GetValueOrDefault(id) is { DeletedAt: null } post && post.Id == id)
    {
      var row = PostRows.From(post, page.PostElections, page.ElectionVotes, page.Bookmarks, page.PostLinkEmbeds) with
      {
        ViewerId = viewerId,
        IsStaffViewer = isStaffViewer,
      };
      if (!row.ShowBodyContent) return null;
      var metrics = page.PostsMetrics?.GetValueOrDefault(id);
      return new(TitleText(post.Title), row.BodyHtml, row.Body, row, metrics?.Count?.Descendants,
          metrics?.CountCapped.Descendants == true, null, null);
    }
    if (type != "rss_feed_item" || page.RssFeedItems?.GetValueOrDefault(id) is not { } item || item.Id != id)
      return null;
    return new(TitleText(item.Data?.Title), page.RssFeedItemContentHtml?.GetValueOrDefault(id),
        item.Data?.Description, null, null, false, page.RssFeedItemElections?.GetValueOrDefault(id),
        page.ElectionVotes?.GetValueOrDefault(id)?.Choice);
  }
}
