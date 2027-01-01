using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Posts;

public sealed partial class CommentThreadViewModel
{
  /// <summary>Set while a community post is unpublished. Any value counts, known or not.</summary>
  public string? CommunityReviewState => rootPostResponse?.CommunityReviewState;

  public bool IsRootUnpublished => CommunityReviewState is not null;

  public bool IsRootReadOnly => CommunityReviewNotice.IsReadOnly(CommunityReviewState);

  public string? CommunityRejectionReason =>
      IsRootReadOnly && !string.IsNullOrWhiteSpace(rootPostResponse?.CommunityRejectionReason)
          ? rootPostResponse.CommunityRejectionReason : null;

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
  private async Task RereadRootAfterEditAsync(Post saved, int generation, CancellationToken cancellationToken)
  {
    bool Superseded() => generation != loadGeneration;
    if (Superseded() || rootPostResponse is not { } before) return;
    var wasUnpublished = IsRootUnpublished;
    rootPostResponse = before with
    {
      Post = saved with
      {
        // A text or link PATCH can omit the scores. Keep the draft's baseline until an authoritative read.
        ReviewTopicRatings = saved.ReviewTopicRatings ?? before.Post.ReviewTopicRatings,
        ProofVerified = saved.ProofVerified ?? before.Post.ProofVerified,
        CanEditContent = saved.CanEditContent ?? before.Post.CanEditContent,
        CanDelete = saved.CanDelete ?? before.Post.CanDelete,
        CanLock = saved.CanLock ?? before.Post.CanLock,
        // The edit response carries no series controls.
        ExperienceSeriesNeighbors = saved.ExperienceSeriesNeighbors ?? before.Post.ExperienceSeriesNeighbors,
        CanAddExperienceFollowUp = saved.CanAddExperienceFollowUp ?? before.Post.CanAddExperienceFollowUp,
        CanFollowExperienceSeries = saved.CanFollowExperienceSeries ?? before.Post.CanFollowExperienceSeries,
        ExperienceTemplateKey = saved.ExperienceTemplateKey ?? before.Post.ExperienceTemplateKey,
      },
      Html = null,
    };

    try
    {
      var proofAtRead = proofRevision;
      var root = await postsService.FetchPostAsync(saved.Id, cancellationToken).ConfigureAwait(true);
      if (Superseded()) return;
      // Keep the fresh post and moderation state, but never undo a newer proof change.
      if (proofAtRead != proofRevision && RootPost is { } latest && latest.Id == root.Post.Id)
        root = root with { Post = root.Post with { ProofVerified = latest.ProofVerified } };
      if (root.CommunityReviewState is not null)
      {
        ShowUnpublished(root);
        return;
      }
      rootPostResponse = root;
      if (wasUnpublished) await LoadPublishedDiscussionAsync(cancellationToken).ConfigureAwait(true);
    }
    catch (VouchaApiException ex) when (ex.StatusCode is
        HttpStatusCode.NotFound or HttpStatusCode.Gone or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
    {
      if (Superseded()) return;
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

  // Loaded as further pages, so a failure keeps the post and offers a retry.
  private async Task LoadPublishedDiscussionAsync(CancellationToken cancellationToken)
  {
    descendantPages.RestoreContinuation(null, hasMore: true);
    await LoadMoreDescendantsAsync(cancellationToken).ConfigureAwait(true);
    if (FocusedCommentId is null) return;
    ancestorPages.RestoreContinuation(null, hasMore: true);
    await LoadMoreAncestorsAsync(cancellationToken).ConfigureAwait(true);
  }
}
