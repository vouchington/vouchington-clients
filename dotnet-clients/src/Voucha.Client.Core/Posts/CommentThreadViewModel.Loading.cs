using Voucha.Client.Core.Api;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Posts;

public sealed partial class CommentThreadViewModel
{
  private async Task LoadInternalAsync(string? focusedCommentId, CancellationToken cancellationToken)
  {
    var normalizedFocusedCommentId = TrimmedText.NonEmpty(focusedCommentId);
    var generation = ++loadGeneration;
    ResetForLoad(normalizedFocusedCommentId);

    try
    {
      var rootTask = Observed(postsService.FetchPostAsync(rootIdOrSlug, cancellationToken));
      var descendantsTask = Observed(postsService.FetchPostDescendantsPageAsync(rootIdOrSlug, null, 100, cancellationToken));
      Task<PostThreadResponse>? ancestorsTask = normalizedFocusedCommentId is null
          ? null
          : Observed(postsService.FetchPostAncestorsPageAsync(normalizedFocusedCommentId, null, 5, cancellationToken));

      var root = await rootTask.ConfigureAwait(true);
      if (generation != loadGeneration) return;
      if (root.CommunityReviewState is not null)
      {
        ShowUnpublished(root);
        return;
      }

      if (ancestorsTask is null)
      {
        await descendantsTask.ConfigureAwait(true);
      }
      else
      {
        await Task.WhenAll(descendantsTask, ancestorsTask).ConfigureAwait(true);
      }

      if (generation != loadGeneration) return;
      rootPostResponse = root;
      ReplaceDescendantsEnvelope(await descendantsTask.ConfigureAwait(true));
      if (ancestorsTask is null)
      {
        ancestorPages.Reset();
        ancestorsResponse = null;
        NotifyAncestorPagination();
      }
      else
      {
        ReplaceAncestorsEnvelope(await ancestorsTask.ConfigureAwait(true));
      }
      AncestorPosts = BuildAncestorPosts();
      FocusedComment = ResolveFocusedComment();
      ApplyServerCollapse(CommentBookmarks);
      RebuildComments();
      State = LoadState.Loaded;
    }
    catch (OperationCanceledException)
    {
      if (generation == loadGeneration) State = LoadState.Idle;
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
      if (generation != loadGeneration) return;
      State = LoadState.Error;
      ErrorMessage = ex.Message;
      Comments = [];
      AncestorPosts = [];
      FocusedComment = null;
    }
    finally
    {
      if (generation == loadGeneration)
      {
        IsLoadingAncestors = false;
        IsLoadingDescendants = false;
      }
    }
  }

  // A load can return before it awaits every request. An unobserved failure would be reported as a crash.
  private static Task<T> Observed<T>(Task<T> request)
  {
    _ = request.ContinueWith(static failed => _ = failed.Exception, CancellationToken.None,
        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    return request;
  }

  private void ResetForLoad(string? focusedCommentId)
  {
    ResetCollapseRequests();
    State = LoadState.Loading;
    ErrorMessage = null;
    FocusedCommentId = TrimmedText.NonEmpty(focusedCommentId);
    rootPostResponse = null;
    descendantsResponse = null;
    descendantPages.Reset();
    NotifyDescendantPagination();
    ancestorPages.Reset();
    NotifyAncestorPagination();
    ancestorsResponse = null;
    AncestorPosts = [];
    Comments = [];
    FocusedComment = null;
    IsLoadingDescendants = true;
    IsLoadingAncestors = focusedCommentId is not null;
  }

  private Post[] BuildAncestorPosts()
  {
    if (ancestorsResponse is null) return [];

    return ancestorsResponse.Results
        .Select(result => EntityId(result) is { } id && ancestorsResponse.Posts.TryGetValue(id, out var post) ? post : null)
        .Where(post => post is not null && !string.Equals(post!.Id, FocusedCommentId, StringComparison.Ordinal))
        .Select(post => post!)
        .ToArray();
  }

  private Post? ResolveFocusedComment()
  {
    if (FocusedCommentId is null) return null;

    if (ancestorsResponse?.Posts.TryGetValue(FocusedCommentId, out var ancestorFocused) == true)
    {
      return ancestorFocused;
    }

    return descendantsResponse?.Posts.TryGetValue(FocusedCommentId, out var descendantFocused) == true
        ? descendantFocused
        : null;
  }

  private void RebuildComments()
  {
    Comments = descendantsResponse is null ? [] : BuildThreadNodes(descendantsResponse, Sort);
  }
}
