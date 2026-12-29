using System.Globalization;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Analytics;

public sealed class ReaderClick
{
  private ReaderClick(ProductEvent activity) => Activity = activity;
  internal ProductEvent Activity { get; }

  public static ReaderClick Article(string itemId) =>
      new(new("click", "rss_feed_item", itemId, "article_url"));

  public static ReaderClick PostSource(string postId, string? itemId) =>
      new(new("click", "post", postId, "rss_feed_item", itemId));

  public static ReaderClick PostReference(string postId, long reference) =>
      new(new("click", "post", postId, "hacker_news", reference.ToString(CultureInfo.InvariantCulture)));

  public static ReaderClick ArticleReference(string itemId, long reference) =>
      new(new("click", "rss_feed_item", itemId, "hacker_news", reference.ToString(CultureInfo.InvariantCulture)));
}
