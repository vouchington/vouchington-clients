using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Posts;

public sealed partial class ReviewExperiencePickerViewModel
{
  private PostResponse? editing;
  private (string? AccountId, long Epoch)? author;
  private int preservedLinks;

  private bool IsCurrentEditor => editing is null || author == sessionStore?.Current.MemberBinding;

  private bool HasRoom => linkLimit is null || Selected.Count + preservedLinks < linkLimit;

  internal void StartEdit(PostResponse review)
  {
    editing = review;
    author = viewer;
    isAnonymous = review.Post.IsAnonymous == true;
    var saved = review.ReviewEditableLinkedExperiences!;
    // Archived and opposite-anonymity links remain on the server and still count toward its limit.
    preservedLinks = Math.Max(0, review.ReviewSavedExperienceLinkCount!.Value - saved.Count);
    Selected.AddRange(saved.Select(item => new ReviewExperienceOption(item.Id, item.Title, item.LinguaRsDetectedLanguage)));
    pages.Reset(Selected);
  }

  internal UpdatePostBody? EditBody(PostResponse? root, string postId, string markdown)
  {
    if (!IsCurrentEditor || editing is null || editing.Post.Id != postId || !ReferenceEquals(editing, root)) return null;
    var ids = SubmittedIds ?? [];
    var unchanged = ids.ToHashSet(StringComparer.Ordinal).SetEquals(editing.ReviewEditableLinkedExperiences!.Select(item => item.Id));
    return new UpdatePostBody(Markdown: markdown, ReviewExperienceIds: unchanged ? null : ids)
    {
      ExpectedSessionEpoch = author?.Epoch,
    };
  }
}
