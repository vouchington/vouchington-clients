using Voucha.Client.App.Pages;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Posts;
using System.Text.Json;

namespace Voucha.Client.App;

public sealed partial class AppShell
{
  private Task? TryOpenPostRouteAsync(NativeDeepLinkResolution resolution)
  {
    if (resolution.DestinationId == NativeRouteDestinationId.PostCompose &&
        resolution.Match is { } composeMatch &&
        TryGetComposePostType(composeMatch, out var postType))
    {
      var page = serviceProvider.GetRequiredService<PostComposePage>();
      if (page.BindingContext is PostComposeViewModel viewModel)
      {
        viewModel.ResetDraft();
        if (postType == PostComposeTypes.Experience &&
            composeMatch.QueryValue("follow_up_to") is { Length: > 0 } anchorId)
        {
          // Marks the draft as a follow-up before the page shows, and reports its own failures.
          _ = viewModel.BeginFollowUpAsync(anchorId);
          return Navigation.PushAsync(page);
        }

        viewModel.PostType = postType;
        viewModel.CommunitySlug = composeMatch.Param("slug") ?? composeMatch.QueryValue("community") ?? "";
        viewModel.RelatedLinkIdentifier = string.Join(",", QueryList(composeMatch.QueryValue("related_url_ids")));
        var topicId = composeMatch.QueryValue("topic_id") ?? "";
        switch (postType)
        {
          case PostComposeTypes.Review:
            viewModel.ReviewTopicId = topicId;
            break;
          case PostComposeTypes.Experience when !string.IsNullOrWhiteSpace(topicId):
            viewModel.StructuredDataJson = ExperienceTopicSeedJson(topicId);
            break;
          case PostComposeTypes.Discussion:
            viewModel.DiscussionCategoryTopicId = topicId;
            viewModel.AddDiscussionCategoryTopic();
            break;
        }
      }

      return Navigation.PushAsync(page);
    }

    if (resolution.DestinationId != NativeRouteDestinationId.PostDetail ||
        resolution.Match?.Param("id", "idOrSlug") is not { } postId)
    {
      return null;
    }

    return OpenPostDetailAsync(postId, resolution.Match.Param("commentId"));
  }

  private Task OpenPostDetailAsync(string postId, string? commentId) =>
      Navigation.PushAsync(new PostDetailPage(
        serviceProvider.GetRequiredService<ICommentThreadService>(),
        serviceProvider.GetRequiredService<IPostsService>(),
        serviceProvider.GetRequiredService<ISessionStore>(),
        serviceProvider,
        postId,
        commentId));

  private static bool TryGetComposePostType(NativeRouteMatch match, out string postType)
  {
    postType = match.Path switch
    {
      "/discussions/create" => PostComposeTypes.Discussion,
      "/reviews/create" => PostComposeTypes.Review,
      "/experiences/create" => PostComposeTypes.Experience,
      "/links/create" => PostComposeTypes.Link,
      "/articles/create" => PostComposeTypes.Article,
      "/blog/create" => PostComposeTypes.Blog,
      _ when match.Path.StartsWith("/communities/", StringComparison.Ordinal) &&
          match.Path.EndsWith("/posts/create", StringComparison.Ordinal) => PostComposeTypes.Discussion,
      _ => "",
    };
    return postType.Length > 0;
  }

  private static IEnumerable<string> QueryList(string? value) =>
      (value ?? "")
          .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
          .Take(20);

  private static string ExperienceTopicSeedJson(string topicId) =>
      JsonSerializer.Serialize(new { topic_ids = new[] { topicId } });
}
