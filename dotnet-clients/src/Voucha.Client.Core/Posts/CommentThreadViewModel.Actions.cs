using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Contributions;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public sealed partial class CommentThreadViewModel
{
  public Task ReloadAsync(CancellationToken cancellationToken = default) =>
      LoadInternalAsync(FocusedCommentId, cancellationToken);

  public async Task VotePostAsync(string postId, ElectionVoteChoice? choice, CancellationToken cancellationToken = default)
  {
    if (IsRootReadOnly) return;
    var shouldReload = await EmailVerificationGate.RunAsync(
        async () =>
        {
          if (choice is { } selected)
          {
            await postsService.VotePostAsync(postId, selected, cancellationToken).ConfigureAwait(true);
          }
          else
          {
            await postsService.ClearPostVoteAsync(postId, cancellationToken).ConfigureAwait(true);
          }
          return true;
        },
        ex =>
        {
          ErrorMessage = ex.ApiMessage ?? ex.Message;
          return false;
        }).ConfigureAwait(true);
    if (shouldReload)
    {
      await ReloadAsync(cancellationToken).ConfigureAwait(true);
    }
  }

  public async Task ToggleSavePostAsync(string postId, bool isSaved, CancellationToken cancellationToken = default)
  {
    if (IsRootReadOnly) return;
    if (isSaved)
    {
      await postsService.UnbookmarkPostAsync(postId, predicate: "save", cancellationToken: cancellationToken).ConfigureAwait(true);
    }
    else
    {
      await postsService.BookmarkPostAsync(postId, predicate: "save", cancellationToken: cancellationToken).ConfigureAwait(true);
    }

    await ReloadAsync(cancellationToken).ConfigureAwait(true);
  }

  public async Task<bool> ReplyAsync(
      string parentPostId,
      string markdown,
      bool isAnonymous = false,
      string? turnstileToken = null,
      CancellationToken cancellationToken = default)
  {
    if (IsRootReadOnly) return false;
    var posts = mutationPostsService ?? throw new InvalidOperationException("Replying requires a post mutation service.");
    var body = new CreatePostBody(
        "comment",
        string.Empty,
        markdown,
        turnstileToken,
        ParentId: parentPostId,
        RootId: RootPostId,
        IsAnonymous: isAnonymous);
    var canonicalIntent = ContributionRequestIdentity.CanonicalIntent(body);
    var commentScope = $"comment\u001f{parentPostId}";
    var idempotencyKey = contributionIdentity.KeyFor(commentScope, canonicalIntent);
    try
    {
      var created = await EmailVerificationGate.RunAsync(
          async () =>
          {
            await posts.CreatePostAsync(body, idempotencyKey, cancellationToken).ConfigureAwait(true);
            contributionIdentity.Complete(commentScope, canonicalIntent);
            return true;
          },
          ex =>
          {
            ErrorMessage = ex.ApiMessage ?? ex.Message;
            return false;
          }).ConfigureAwait(true);
      if (created)
      {
        await ReloadAsync(cancellationToken).ConfigureAwait(true);
      }
      return created;
    }
    catch (VouchaApiException ex) when (ex.ErrorCode is "CONTRIBUTION_ADMISSION_IN_PROGRESS" or "IDEMPOTENCY_KEY_REUSED" or "CONTRIBUTION_QUOTA_EXCEEDED")
    {
      if (ex.ErrorCode == "IDEMPOTENCY_KEY_REUSED")
      {
        contributionIdentity.Abandon(commentScope, canonicalIntent);
      }
      ErrorMessage = ex.ErrorCode switch
      {
        "CONTRIBUTION_ADMISSION_IN_PROGRESS" => localization.Localize(UiMessageKey.NativeTaxonomyContributionAdmissionInProgress),
        "IDEMPOTENCY_KEY_REUSED" => localization.Localize(UiMessageKey.NativeTaxonomyContributionAdmissionIdempotencyMismatch),
        _ => localization.Localize(UiMessageKey.NativeTaxonomyContributionAdmissionCapacityUnavailable),
      };
      return false;
    }
  }

  public ReviewExperiencePickerViewModel? BeginReviewEdit(string postId, ISessionStore session, IUiLocalization labels)
  {
    ArgumentNullException.ThrowIfNull(session);
    ArgumentNullException.ThrowIfNull(labels);
    if (IsRootReadOnly || mutationPostsService is null || rootPostResponse is not
      {
        Post: { PostType: "review", CanEditContent: true, CreatedById: { } author } post,
        ReviewEditableLinkedExperiences: not null, ReviewSavedExperienceLinkCount: not null
      } review ||
        post.Id != postId || author != currentUserId || author != session.Current.Identity?.Id) return null;
    var picker = new ReviewExperiencePickerViewModel(mutationPostsService, session, labels);
    picker.StartEdit(review);
    return picker;
  }

  public Task EditAsync(string postId, string markdown, CancellationToken cancellationToken = default) =>
      EditAsync(postId, markdown, null, cancellationToken);

  public async Task EditAsync(
      string postId, string markdown, ReviewExperiencePickerViewModel? experiences, CancellationToken cancellationToken = default)
  {
    if (IsRootReadOnly) return;
    var posts = mutationPostsService ?? throw new InvalidOperationException("Editing requires a post mutation service.");
    var body = experiences is null ? new UpdatePostBody(Markdown: markdown) : experiences.EditBody(rootPostResponse, postId, markdown);
    if (body is null) return;
    var generation = loadGeneration;
    var edit = ++editSequence;
    var updated = await posts.UpdatePostAsync(postId, body, cancellationToken).ConfigureAwait(true);
    if (experiences is not null && (!experiences.IsAvailable || edit != editSequence)) return;
    if (body.ReviewExperienceIds is not null && rootPostResponse is { } previous)
    {
      // The write omits the link sidecars. Never reuse stale selections if the detail read fails.
      rootPostResponse = previous with
      {
        ReviewLinkedExperiences = null,
        ReviewEditableLinkedExperiences = null,
        ReviewSavedExperienceLinkCount = null,
        ReviewOtherAnonymityExperiences = null,
      };
    }
    if (generation == loadGeneration && RootPost is { CommunityId: not null } root && root.Id == postId)
    {
      await RereadRootAfterEditAsync(updated.Post, generation, edit, cancellationToken).ConfigureAwait(true);
      return;
    }
    await ReloadAsync(cancellationToken).ConfigureAwait(true);
  }

  public async Task ReportAsync(
      string postId,
      string reason,
      string? note = null,
      string? turnstileToken = null,
      CancellationToken cancellationToken = default)
  {
    if (IsRootReadOnly) return;
    await postsService.ReportAsync(new ReportBody("post", postId, reason, note, turnstileToken), cancellationToken).ConfigureAwait(true);
  }

  public async Task DeleteAsync(string postId, CancellationToken cancellationToken = default)
  {
    if (IsRootReadOnly) return;
    await postsService.DeletePostAsync(postId, cancellationToken).ConfigureAwait(true);
    if (postId == RootPostId || DirectReplyCount(postId) > 0 ||
        descendantsResponse?.Posts.Values.Any(post => post.ParentId == postId) == true ||
        !TombstoneDescendant(postId))
    {
      await ReloadAsync(cancellationToken).ConfigureAwait(true);
    }
  }

  public async Task LockAsync(string postId, CancellationToken cancellationToken = default)
  {
    if (IsRootReadOnly) return;
    await postsService.LockPostAsync(postId, cancellationToken).ConfigureAwait(true);
    await ReloadAsync(cancellationToken).ConfigureAwait(true);
  }

  public async Task UnlockAsync(string postId, CancellationToken cancellationToken = default)
  {
    if (IsRootReadOnly) return;
    await postsService.UnlockPostAsync(postId, cancellationToken).ConfigureAwait(true);
    await ReloadAsync(cancellationToken).ConfigureAwait(true);
  }
}
