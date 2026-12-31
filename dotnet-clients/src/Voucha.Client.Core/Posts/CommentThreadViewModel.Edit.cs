using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public sealed partial class CommentThreadViewModel
{
  private bool editing;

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
    if (editing || experiences is { IsAvailable: false }) return;
    if (IsRootReadOnly && experiences is null) return;
    editing = true;
    try
    {
      await SaveEditAsync(postId, markdown, experiences, cancellationToken).ConfigureAwait(true);
    }
    finally
    {
      editing = false;
    }
  }

  private async Task SaveEditAsync(
      string postId, string markdown, ReviewExperiencePickerViewModel? experiences, CancellationToken cancellationToken)
  {
    var posts = mutationPostsService ?? throw new InvalidOperationException("Editing requires a post mutation service.");
    var body = experiences is null ? new UpdatePostBody(Markdown: markdown) : experiences.EditBody(rootPostResponse, postId, markdown);
    if (body is null || IsRootReadOnly)
    {
      throw new InvalidOperationException(localization.Localize(UiMessageKey.NativeSwiftModerationReportsReviewQueueUpdateFailed));
    }
    var generation = loadGeneration;
    var proofAtWrite = proofRevision;
    var updated = await posts.UpdatePostAsync(postId, body, cancellationToken).ConfigureAwait(true);
    if (experiences is not null && !experiences.IsAvailable) return;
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
      var saved = proofAtWrite == proofRevision ? updated.Post : updated.Post with { ProofVerified = root.ProofVerified };
      await RereadRootAfterEditAsync(saved, generation, cancellationToken).ConfigureAwait(true);
      return;
    }
    await ReloadAsync(cancellationToken).ConfigureAwait(true);
  }
}
