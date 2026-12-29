using System.Globalization;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.Core.Fediverse;

public static class BlueskyPostShare
{
  public static Uri? Compose(Post post, string? communityReviewState, NavigationViewer viewer, Uri webBase)
  {
    ArgumentNullException.ThrowIfNull(post);
    ArgumentNullException.ThrowIfNull(viewer);
    ArgumentNullException.ThrowIfNull(webBase);
    if (!viewer.IsAuthenticated || viewer.FeatureFlags?.GetValueOrDefault("fediverse") != true ||
        communityReviewState is not null || CommentPlaceholder.IsPlaceholder(post) ||
        post is not { Privacy: "public", Broadcast: "everyone", ClearanceStatus: "approved", DeletedAt: null, ParentId: null } ||
        !webBase.IsAbsoluteUri || webBase.Scheme is not ("https" or "http") || webBase.UserInfo.Length > 0) return null;

    var route = post.PostType switch
    {
      "blog_post" => "blog-post",
      "review" or "discussion" or "experience" or "article" or "story" or "link" => post.PostType,
      _ => null,
    };
    var key = string.IsNullOrWhiteSpace(post.Slug) ? post.Id : post.Slug;
    if (route is null || string.IsNullOrWhiteSpace(key) || key is "." or "..") return null;
    var link = new Uri(webBase, $"/{route}/{Uri.EscapeDataString(key)}").AbsoluteUri;
    // The absolute URL is ASCII after escaping. Preserve it in full and spend the remainder on the title.
    if (link.Length > 300) return null;
    var title = ShortTitle(post.Title ?? string.Empty, 300 - link.Length - 2);
    var text = title.Length == 0 ? link : $"{title}\n\n{link}";
    return new Uri($"https://bsky.app/intent/compose?text={Uri.EscapeDataString(text)}");
  }

  private static string ShortTitle(string title, int budget)
  {
    if (budget <= 0) return string.Empty;
    var starts = StringInfo.ParseCombiningCharacters(title);
    if (starts.Length <= budget) return title;
    return title[..starts[budget - 1]].TrimEnd() + "…";
  }
}
