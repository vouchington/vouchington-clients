using Voucha.Client.Core.Support;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Posts;

public sealed partial class PostComposeViewModel
{
  private int imageDraftGeneration;

  public void SetReviewTopicRatings(IReadOnlyList<PostComposeTopicRatingDraft> ratings)
  {
    ReviewTopicRatings = ratings;
    OnPropertyChanged(nameof(ReviewTopicRatings));
    OnValidationChanged();
  }

  public void SetRelatedUrls(IReadOnlyList<PostComposeRelatedUrlDraft> urls)
  {
    RelatedUrls = urls;
    OnPropertyChanged(nameof(RelatedUrls));
  }

  public void SetImages(IReadOnlyList<PostComposeImageDraft> images)
  {
    Images = NormalizeImages(images);
    OnPropertyChanged(nameof(Images));
    OnPropertyChanged(nameof(CanAddImages));
    OnPropertyChanged(nameof(IsUploadingImages));
    OnPropertyChanged(nameof(ImageCountLabel));
    OnValidationChanged();
  }

  public void ResetDraft()
  {
    if (IsPublishing) return;
    if (postingLimit is not null)
    {
      ErrorMessage = null;
      State = LoadState.Idle;
    }
    if (experiencePublished)
    {
      experiencePublished = false;
      LastResponse = null;
      OnPropertyChanged(nameof(LastResponse));
      OnPropertyChanged(nameof(HasPublished));
      ErrorMessage = null;
      State = LoadState.Idle;
    }
    ResetExperience();
    System.Threading.Interlocked.Increment(ref imageDraftGeneration);
    SetPendingLocalPreview(null, false);
    PostType = PostComposeTypes.Discussion;
    Title = "";
    Slug = "";
    Markdown = "";
    CommunitySlug = "";
    LinkAddress = "";
    LinkIdentifier = "";
    Broadcast = "everyone";
    Privacy = "public";
    IsAnonymous = false;
    DeclaredLanguage = "";
    TurnstileToken = "";
    ExperienceTemplateKey = "";
    StructuredDataJson = "";
    HpWebsite = "";
    HpPhone = "";
    ReviewTopicId = "";
    ReviewRating = "";
    DiscussionCategoryTopicId = "";
    DiscussionCategoryHashtag = "";
    RelatedLinkIdentifier = "";
    ImageId = "";
    ImageCaption = "";
    SetReviewTopicRatings([]);
    SetDiscussionCategories([]);
    SetRelatedUrls([]);
    SetImages([]);
    ReviewExperiences.Reset();
    ApplyFollowUp();
  }

  private int ImageDraftGeneration => System.Threading.Volatile.Read(ref imageDraftGeneration);

  private bool IsCurrentImageDraftGeneration(int generation) => ImageDraftGeneration == generation;

  private async Task CreateRelationsAsync(string postId, int generation, CancellationToken cancellationToken)
  {
    if (relationsService is null) return;
    foreach (var url in EffectiveRelatedUrls())
    {
      if (!AcceptsFollowUpResult(generation)) return;
      await relationsService.CreateAsync(
          new CreateEntityRelationRequest("post", postId, "related", "url", url.Identifier),
          cancellationToken).ConfigureAwait(true);
    }
  }
}
