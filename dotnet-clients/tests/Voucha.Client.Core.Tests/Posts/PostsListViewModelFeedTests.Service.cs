using Voucha.Client.Core.Api;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.Core.Tests.Posts;

public sealed partial class PostsListViewModelFeedTests
{
  private static TaskCompletionSource<PostsFeedResponse> Held() => new(TaskCreationOptions.RunContinuationsAsynchronously);

  private static Task<PostsFeedResponse> Page(string[] ids, string? next = null) => Task.FromResult(Result(ids, next));

  private static PostsFeedResponse Result(string[] ids, string? next = null) => new(
      ids.Select(id => new EntityReference("post", id, id, null, null, null, null, null, null, null, null)).ToArray(),
      new PageInfo(next, next is not null, null),
      ids.ToDictionary(id => id, id => new Post(id, "discussion", id, "Body", "user-1"), StringComparer.Ordinal),
      new Dictionary<string, User>(StringComparer.Ordinal),
      new Dictionary<string, Community>(StringComparer.Ordinal));

  private sealed class ScriptedFeedService(params Task<PostsFeedResponse>[] responses) : IPostsService
  {
    private readonly Queue<Task<PostsFeedResponse>> queue = new(responses);

    public List<FetchPostsFeedRequest> Requests { get; } = [];

    public List<FetchPostsRequest> BrowseRequests { get; } = [];

    public Task<PostsFeedResponse> FetchFeedAsync(FetchPostsFeedRequest request, CancellationToken cancellationToken = default)
    {
      Requests.Add(request);
      return queue.Dequeue();
    }

    public Task<PostsFeedResponse> FetchPostsAsync(FetchPostsRequest request, CancellationToken cancellationToken = default)
    {
      BrowseRequests.Add(request);
      return queue.Dequeue();
    }

    public Task<PostMutationResponse> UpdatePostAsync(string postIdOrSlug, UpdatePostBody body, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PostMutationResponse> ArchivePostAsync(string postIdOrSlug, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PostMutationResponse> UnarchivePostAsync(string postIdOrSlug, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task DeletePostAsync(string postIdOrSlug, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
  }
}
