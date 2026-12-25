using Voucha.Client.Core.Api;
using Voucha.Client.Core.Bookmarks;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

/// <summary>What a moderation history row says about its post. Titles and rules are other people's text.</summary>
public sealed record CommunityModlogDetails(
    UiText? TitleText,
    string? DeclaredLanguage,
    string? DetectedLanguage,
    string? LinkPath,
    UiText? RuleText,
    string? ReinstateSourceKey)
{
  public string? TitleFlowDirection =>
      AuthoredContentLanguage.Resolve(DeclaredLanguage, DetectedLanguage).Direction?.ToString();

  /// <summary>Null when the entry names no post and no automod rule.</summary>
  public static CommunityModlogDetails? From(ModeratorActionView action, ModlogResponse response)
  {
    ArgumentNullException.ThrowIfNull(action);
    ArgumentNullException.ThrowIfNull(response);
    UiText? rule = response.AutomodRules?.GetValueOrDefault(action.Id) is { } automodRule
        ? TrimmedText.NonEmpty(automodRule.RuleText) is { } text
            ? UiText.Localized(UiMessageKey.ExtractedCommunitiesModQueuePostsAutomodRule2a7d4b18, ("rule", text))
            : UiText.Localized(UiMessageKey.ModerationModlogAutomodActed)
        : null;
    var post = action.PostId is { } postId ? response.Posts?.GetValueOrDefault(postId) : null;
    if (post is null) return rule is null ? null : new(null, null, null, null, rule, null);

    var offersReinstate = action.ActionType is "remove" or "reject";
    var reinstate = offersReinstate ? post.ReinstateSourceKey : null;
    var comment = string.Equals(post.PostType, "comment", StringComparison.Ordinal);
    if (!string.Equals(post.TitleState, "shown", StringComparison.Ordinal))
    {
      var deleted = string.Equals(post.TitleState, "deleted", StringComparison.Ordinal);
      var key = (deleted, comment) switch
      {
        (true, true) => UiMessageKey.ModerationModlogCommentDeleted,
        (true, false) => UiMessageKey.ModerationModlogPostDeleted,
        (false, true) => UiMessageKey.ModerationModlogCommentUnavailable,
        (false, false) => UiMessageKey.ModerationModlogPostUnavailable,
      };
      return new(UiText.Localized(key), null, null, null, rule, reinstate);
    }

    var title = TrimmedText.NonEmpty(post.Title);
    return new(
        title is not null
            ? UiText.UserContent(title)
            : UiText.Localized(comment
                ? UiMessageKey.ModerationModlogComment
                : UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewActionUntitledPost45419482),
        title is null ? null : post.DeclaredLanguage,
        title is null ? null : post.LinguaRsDetectedLanguage,
        post.CanOpen ? Path(post, comment) : null,
        rule,
        reinstate);
  }

  private static string? Path(ModlogPost post, bool comment)
  {
    if (!comment) return BookmarkCollectionRowFactory.DestinationForPost(post.PostType, post.Id, post.Slug);
    if (post.RootPostId is not { } rootId || post.RootPostType is not { } rootType) return null;
    var root = BookmarkCollectionRowFactory.DestinationForPost(rootType, rootId, post.RootSlug);
    return string.Concat(root, "/comment/", Uri.EscapeDataString(post.Id));
  }
}
