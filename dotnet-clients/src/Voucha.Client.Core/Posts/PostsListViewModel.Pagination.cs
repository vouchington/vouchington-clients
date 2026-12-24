using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Posts;

public sealed partial class PostsListViewModel
{
  private PostRow[] RowsFrom(PostsFeedResponse response) =>
      response.Results
          .Select(result => response.Posts.TryGetValue(result.EntityId ?? result.Id ?? "", out var post)
              ? SharedBy(
                  RowFrom(post, response.PostElections, response.ElectionVotes, response.Bookmarks, response.MarkdownToHtml, response.PostLinkEmbeds) with { HackerNewsReferences = response.PostHackerNewsReferences?.GetValueOrDefault(post.Id) },
                  result,
                  response.Users)
              : null)
          .Where(post => post is not null)
          .Select(post => post!)
          .ToArray();

  /// <summary>Names the sharer, else keeps the author's byline, as the Swift feed does.</summary>
  private static PostRow SharedBy(PostRow row, EntityReference result, IReadOnlyDictionary<string, User> users) =>
      result.SharedById is { } sharerId &&
      users.GetValueOrDefault(sharerId)?.Username is { } name && !string.IsNullOrWhiteSpace(name)
          ? row with
          {
            SubtitleText = UiText.Localized(
                UiMessageKey.NativeDotnetFeedSharedByUser, ("user", UiText.UserContent(name))),
          }
          : row;

  public async Task LoadMoreAsync(CancellationToken cancellationToken = default)
  {
    if (IsLoading || !HasMore || endCursor is not { } after) return;
    var currentRequest = BeginLoad(NextRequestId());
    await ClientLoadAttempt.RunAsync(
        async () =>
        {
          var response = browsing
              ? await postsService.FetchPostsAsync(
                  activeBrowseRequest with { After = after }, cancellationToken).ConfigureAwait(true)
              : await postsService.FetchFeedAsync(
                  new FetchPostsFeedRequest(activeFeedType, after, PostTypes: activePostTypes, TimeRange: activeTimeRange), cancellationToken).ConfigureAwait(true);
          CompleteLoad(currentRequest, response, append: true);
        },
        () => CompleteCanceled(currentRequest),
        message => CompleteError(currentRequest, message)).ConfigureAwait(true);
  }
}
