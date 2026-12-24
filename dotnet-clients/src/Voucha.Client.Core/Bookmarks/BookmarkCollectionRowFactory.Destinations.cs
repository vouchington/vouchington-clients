using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Bookmarks;

internal static partial class BookmarkCollectionRowFactory
{
  public static string DestinationForPost(Post post) => DestinationForPost(post.PostType, post.Id, post.Slug);

  public static string DestinationForPost(string? postType, string id, string? slug) =>
      $"/{PostSegment(postType)}/{Uri.EscapeDataString(
          string.Equals(postType, "topic_recommendation", StringComparison.Ordinal)
              ? id
              : slug ?? id)}";

  private static string PostSegment(string? postType) => postType switch
  {
    "discussion" => "discussion",
    "story" => "story",
    "article" => "article",
    "blog" or "blog_post" => "blog-post",
    "link" => "link",
    "experience" => "experience",
    "topic_recommendation" => "topic-recommendations",
    _ => "review",
  };

  private static string TopicDestination(Topic topic)
  {
    var identity = Uri.EscapeDataString(
        string.Equals(topic.TopicType, "topic_recommendation", StringComparison.Ordinal)
            ? topic.Id
            : topic.Slug ?? topic.Id);
    var segment = topic.TopicType switch
    {
      "rss_feed" or "source" => "source",
      "topic_recommendation" => "topic-recommendations",
      "fediverse_instance" => "instance",
      "bank_account" => "bank-account",
      "referral_program" => "referral-program",
      "rewards_program" => "rewards-program",
      "rewards_program_status" => "rewards-program-status",
      "card" => "card",
      _ => "topic",
    };
    return string.Concat("/", segment, "/", identity);
  }
}
