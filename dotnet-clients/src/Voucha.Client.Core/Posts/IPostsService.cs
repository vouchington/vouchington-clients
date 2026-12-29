using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Posts;

public interface IPostsService
{
  Task<PostsFeedResponse> FetchFeedAsync(
      FetchPostsFeedRequest request,
      CancellationToken cancellationToken = default);

  Task<PostsFeedResponse> FetchPostsAsync(
      FetchPostsRequest request,
      CancellationToken cancellationToken = default);

  Task<PostMutationResponse> CreatePostAsync(
      CreatePostBody body,
      string idempotencyKey,
      CancellationToken cancellationToken = default) =>
      Task.FromException<PostMutationResponse>(new NotSupportedException(
          "Post creation test doubles must implement the idempotency-aware operation."));

  Task<PostMutationResponse> CreateCommunityPostAsync(
      string communityIdOrSlug,
      CreatePostBody body,
      string idempotencyKey,
      CancellationToken cancellationToken = default) =>
      Task.FromException<PostMutationResponse>(new NotSupportedException(
          "Community post creation test doubles must implement the idempotency-aware operation."));

  Task<PostResponse> FetchPostAsync(string postIdOrSlug, CancellationToken cancellationToken = default) =>
      Task.FromException<PostResponse>(new NotSupportedException("Reading a post is not implemented by this posts service."));

  /// <summary>One content-limits read supplies both composer caps. Missing caps leave validation to the server.</summary>
  Task<(int? Images, int? Markdown)> FetchPostLimitsAsync(CancellationToken cancellationToken = default) =>
      Task.FromResult<(int?, int?)>((null, null));

  /// <summary>The server's cap on experiences one review links; null leaves the picker uncapped.</summary>
  Task<int?> FetchReviewExperienceLinkLimitAsync(CancellationToken cancellationToken = default) =>
      Task.FromResult<int?>(null);

  Task<PostMutationResponse> UpdatePostAsync(
      string postIdOrSlug,
      UpdatePostBody body,
      CancellationToken cancellationToken = default);

  Task<PostMutationResponse> ArchivePostAsync(
      string postIdOrSlug,
      CancellationToken cancellationToken = default);

  Task<PostMutationResponse> UnarchivePostAsync(
      string postIdOrSlug,
      CancellationToken cancellationToken = default);

  Task VotePostAsync(
      string postId,
      ElectionVoteChoice choice,
      CancellationToken cancellationToken = default) =>
      Task.FromException(new NotSupportedException("Semantic post voting is not implemented by this posts service."));

  Task ClearPostVoteAsync(string postId, CancellationToken cancellationToken = default) =>
      Task.FromException(new NotSupportedException("Clearing a post vote is not implemented by this posts service."));

  Task SetPostBookmarkAsync(
      string postId,
      string predicate,
      bool enabled,
      CancellationToken cancellationToken = default) =>
      throw new NotSupportedException("Post bookmark mutations are not implemented by this posts service.");

  Task DeletePostAsync(
      string postIdOrSlug,
      CancellationToken cancellationToken = default);
}
