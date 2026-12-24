using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Posts;

public sealed partial class CommentThreadViewModel
{
  /// <summary>Set while the author's community post is unpublished. Any value counts, known or not.</summary>
  public string? CommunityReviewState => rootPostResponse?.CommunityReviewState;

  public bool IsRootUnpublished => CommunityReviewState is not null;

  // The server refuses the discussion of an unpublished post, so it is shown alone.
  private void ShowUnpublished(PostResponse root)
  {
    rootPostResponse = root;
    ClearDiscussion();
    State = LoadState.Loaded;
  }

  private void ClearDiscussion()
  {
    descendantsResponse = null;
    descendantPages.Reset();
    NotifyDescendantPagination();
    ancestorsResponse = null;
    ancestorPages.Reset();
    NotifyAncestorPagination();
    AncestorPosts = [];
    Comments = [];
    FocusedComment = null;
  }

  // An edit can leave a community post waiting, publish it, or remove it. The saved text is shown first,
  // so a failed second read never looks like a lost edit.
  private async Task RereadRootAfterEditAsync(Post saved, CancellationToken cancellationToken)
  {
    if (rootPostResponse is not { } before) return;
    var generation = loadGeneration;
    var wasUnpublished = IsRootUnpublished;
    rootPostResponse = before with
    {
      Post = saved with
      {
        CanEditContent = saved.CanEditContent ?? before.Post.CanEditContent,
        CanDelete = saved.CanDelete ?? before.Post.CanDelete,
        CanLock = saved.CanLock ?? before.Post.CanLock,
      },
      Html = null,
    };

    try
    {
      var root = await postsService.FetchPostAsync(saved.Id, cancellationToken).ConfigureAwait(true);
      if (generation != loadGeneration) return;
      if (root.CommunityReviewState is not null)
      {
        ShowUnpublished(root);
        return;
      }
      rootPostResponse = root;
      if (!wasUnpublished) return;
      var descendants = await postsService.FetchPostDescendantsPageAsync(saved.Id, null, 100, cancellationToken).ConfigureAwait(true);
      if (generation != loadGeneration) return;
      ReplaceDescendantsEnvelope(descendants);
      ApplyServerCollapse(CommentBookmarks);
      RebuildComments();
    }
    catch (VouchaApiException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
    {
      if (generation != loadGeneration) return;
      rootPostResponse = null;
      ClearDiscussion();
      State = LoadState.Error;
      ErrorMessage = ex.Message;
    }
    catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
        ex is HttpRequestException or JsonException or IOException or OperationCanceledException)
    {
      // The edit is saved and already on screen, so a failed read changes nothing.
    }
  }
}
