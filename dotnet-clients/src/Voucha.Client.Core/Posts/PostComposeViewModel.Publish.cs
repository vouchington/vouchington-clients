using Voucha.Client.Core.Api;
using Voucha.Client.Core.Images;
using Voucha.Client.Core.Contributions;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Posts;

public sealed partial class PostComposeViewModel
{
  public async Task<bool> PublishAsync(CancellationToken cancellationToken = default)
  {
    RefreshFollowUpAccount();
    var generation = followUpGeneration;
    // A published follow-up is final: another tap or a cleared form must not post it again.
    if (IsPublishing || followUpPublished || experiencePublished) return false;
    if (IsFollowUp && !IsFollowUpReady) return false;

    var validation = Validation;
    if (!validation.CanPublish)
    {
      ErrorMessage = validation.Message;
      State = LoadState.Error;
      return false;
    }

    State = LoadState.Loading;
    ErrorMessage = null;
    var destinationIntent = IsCommunityPost ? $"community\u001f{CommunitySlug.Trim()}" : "global";
    var currentBody = BuildBody();
    var saves = CaptureProfileSaves(currentBody);
    var canonicalIntent = $"{destinationIntent}\u001f{ContributionRequestIdentity.CanonicalIntent(currentBody)}";
    var idempotencyKey = contributionIdentity.KeyFor("post", canonicalIntent);
    try
    {
      var response = await EmailVerificationGate.RunAsync<PostMutationResponse?>(
          async () =>
          {
            return IsCommunityPost
                ? await postsService.CreateCommunityPostAsync(
                    CommunitySlug.Trim(),
                    currentBody,
                    idempotencyKey,
                    cancellationToken).ConfigureAwait(true)
                : await postsService.CreatePostAsync(
                    currentBody,
                    idempotencyKey,
                    cancellationToken).ConfigureAwait(true);
          },
          ex =>
          {
            if (!AcceptsFollowUpResult(generation)) return null;
            TurnstileToken = "";
            CompleteError(ex.Message);
            return null;
          }).ConfigureAwait(true);
      if (response is null || !AcceptsFollowUpResult(generation)) return false;
      contributionIdentity.Complete("post", canonicalIntent);
      followUpPublished = IsFollowUp;
      experiencePublished = currentBody.PostType == PostComposeTypes.Experience;
      var warning = await SaveProfileAsync(saves, response.Post.Id, generation, cancellationToken).ConfigureAwait(true);
      if (!AcceptsFollowUpResult(generation)) return false;
      LastResponse = response;
      OnPropertyChanged(nameof(LastResponse));
      OnPropertyChanged(nameof(HasPublished));
      if (warning is null) State = LoadState.Loaded;
      else CompleteError(warning);
      try
      {
        await CreateRelationsAsync(response.Post.Id, generation, cancellationToken).ConfigureAwait(true);
      }
      catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException)
      {
        System.Diagnostics.Debug.WriteLine($"Failed to create post relations: {ex.Message}");
      }

      return AcceptsFollowUpResult(generation);
    }
    catch (OperationCanceledException)
    {
      if (!AcceptsFollowUpResult(generation)) return false;
      State = LoadState.Idle;
      return false;
    }
    catch (VouchaApiException ex)
    {
      if (!AcceptsFollowUpResult(generation)) return false;
      if (ex.ErrorCode == "IDEMPOTENCY_KEY_REUSED")
      {
        contributionIdentity.Abandon("post", canonicalIntent);
      }
      TurnstileToken = "";
      CompleteError(ContributionErrorMessage(ex));
      return false;
    }
    catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
    {
      if (!AcceptsFollowUpResult(generation)) return false;
      TurnstileToken = "";
      CompleteError(ex.Message);
      return false;
    }
  }

  private CreatePostBody BuildBody()
  {
    TryParseStructuredData(out var structuredData);
    return new CreatePostBody(
        PostType.Trim(),
        Title.Trim(),
        Markdown,
        TrimmedText.NonEmpty(TurnstileToken),
        CanEditSlug ? TrimmedText.NonEmpty(Slug) : null,
        TrimmedText.NonEmpty(Broadcast),
        TrimmedText.NonEmpty(Privacy),
        IsAnonymous,
        PostType == PostComposeTypes.Link ? ParseUri(LinkAddress) : null,
        PostType == PostComposeTypes.Link ? TrimmedText.NonEmpty(LinkIdentifier) : null,
        ReviewTopicRatings: PostType == PostComposeTypes.Review
            ? EffectiveReviewTopicRatings().Select(x => new CreatePostReviewTopicRatingInput(
                x.TopicId,
                x.Rating)).ToArray()
            : null,
        Images: EffectiveImages().Select(x => new CreatePostImageInput(
            x.ImageId,
            x.OrderIndex,
            TrimmedText.NonEmpty(x.Caption))).ToArray(),
        ExperienceTemplateKey: PostType == PostComposeTypes.Experience ? SubmittedExperienceTemplate : null,
        StructuredData: PostType == PostComposeTypes.Experience ? structuredData : null,
        DeclaredLanguage: TrimmedText.NonEmpty(DeclaredLanguage),
        HpWebsite: TrimmedText.NonEmpty(HpWebsite),
        HpPhone: TrimmedText.NonEmpty(HpPhone),
        Categories: EffectiveDiscussionCategories(),
        FollowUpToPostId: followUp?.PostId,
        SubjectIndividualId: IsFollowUp ? followUp?.SubjectIndividualId : IsExperienceType ? Subject?.IndividualId : null,
        ReviewExperienceIds: IsReviewType ? ReviewExperiences.SubmittedIds : null)
    {
      ExpectedSessionEpoch = IsExperienceType ? experienceAccount?.Epoch : null,
    };
  }

  private IReadOnlyList<PostComposeTopicRatingDraft> EffectiveReviewTopicRatings()
  {
    if (ReviewTopicRatings.Count > 0) return ReviewTopicRatings;
    return int.TryParse(ReviewRating, out var rating) && !string.IsNullOrWhiteSpace(ReviewTopicId)
        ? [new PostComposeTopicRatingDraft(ReviewTopicId.Trim(), rating)]
        : [];
  }

  private IReadOnlyList<PostComposeRelatedUrlDraft> EffectiveRelatedUrls() =>
      RelatedUrls.Count > 0
          ? RelatedUrls
          : IdentifierList(RelatedLinkIdentifier).Select(id => new PostComposeRelatedUrlDraft(id)).ToArray();

  private PostComposeImageDraft[] EffectiveImages()
  {
    var readyImages = Images.Where(image => image.IsReady).ToArray();
    if (readyImages.Length > 0) return readyImages;
    return string.IsNullOrWhiteSpace(ImageId)
        ? []
        : [new PostComposeImageDraft(ImageId.Trim(), 0, TrimmedText.NonEmpty(ImageCaption))];
  }

  private void CompleteError(string message)
  {
    ErrorMessage = message;
    State = LoadState.Error;
  }

  private string ContributionErrorMessage(VouchaApiException exception) =>
      exception.ErrorCode switch
      {
        "CONTRIBUTION_ADMISSION_IN_PROGRESS" => localization.Localize(
            UiMessageKey.NativeTaxonomyContributionAdmissionInProgress),
        "CONTRIBUTION_QUOTA_EXCEEDED" => localization.Localize(
            UiMessageKey.NativeTaxonomyContributionAdmissionCapacityUnavailable),
        "IDEMPOTENCY_KEY_REUSED" => localization.Localize(
            UiMessageKey.NativeTaxonomyContributionAdmissionIdempotencyMismatch),
        "STRUCTURED_DATA_FIELD_REQUIRED" or "STRUCTURED_DATA_INVALID" => ExperienceFieldMessage(exception),
        "POST_TITLE_TOO_LONG" => localization.Localize(UiMessageKey.SharedPostTitleLimit),
        "POST_WRITE_SERIALIZATION_CONFLICT" => localization.Localize(UiMessageKey.SharedRequestErrorPostWriteConflict),
        "POST_IMAGE_LIMIT_REACHED" => localization.Localize(UiMessageKey.SharedPostImageLimit),
        "POST_CATEGORY_LIMIT_REACHED" => localization.Localize(UiMessageKey.SharedPostCategoryLimit),
        _ => ImagePlacementErrors.Message(exception, localization),
      };

  private static Uri? ParseUri(string value) =>
      Uri.TryCreate(TrimmedText.NonEmpty(value), UriKind.Absolute, out var uri) ? uri : null;

  private static IEnumerable<string> IdentifierList(string? value) =>
      (value ?? "")
          .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
          .Take(20);
}
