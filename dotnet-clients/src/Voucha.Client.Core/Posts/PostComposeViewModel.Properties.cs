using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Posts;

public sealed partial class PostComposeViewModel
{
  public string PostType
  {
    get => postType;
    set
    {
      if (IsFollowUp && value != PostComposeTypes.Experience) return;
      if (IsPublishing || experiencePublished) return;
      var wasExperience = IsExperienceType;
      if (!SetDraftProperty(ref postType, value)) return;
      if (wasExperience) ResetExperience();
      OnPropertyChanged(nameof(IsLinkType));
      OnPropertyChanged(nameof(IsReviewType));
      OnPropertyChanged(nameof(IsExperienceType));
      OnPropertyChanged(nameof(IsDiscussionType));
    }
  }

  public string Title { get => title; set => SetDraftProperty(ref title, value); }

  public string Slug { get => slug; set => SetDraftProperty(ref slug, value); }

  public string Markdown
  {
    get => markdown;
    set
    {
      if (SetDraftProperty(ref markdown, value)) OnPropertyChanged(nameof(PostLengthWarning));
    }
  }

  public string CommunitySlug
  {
    get => communitySlug;
    set
    {
      if (IsFollowUp && !string.IsNullOrEmpty(value)) return;
      if (SetDraftProperty(ref communitySlug, value))
      {
        OnPropertyChanged(nameof(IsCommunityPost));
        OnPropertyChanged(nameof(AvailablePostTypes));
        if (IsCommunityPost && !PostComposeTypes.CommunityTypes.Contains(PostType, StringComparer.Ordinal))
        {
          PostType = PostComposeTypes.Discussion;
        }
      }
    }
  }

  public string LinkAddress { get => linkAddress; set => SetDraftProperty(ref linkAddress, value); }

  public string LinkIdentifier { get => linkIdentifier; set => SetDraftProperty(ref linkIdentifier, value); }

  public string Broadcast { get => broadcast; set => SetDraftProperty(ref broadcast, value); }

  public string Privacy { get => privacy; set => SetDraftProperty(ref privacy, value); }

  public bool IsAnonymous
  {
    get => isAnonymous;
    // A follow-up keeps the anonymity of the experience it continues.
    set
    {
      if (SetDraftProperty(ref isAnonymous, followUp?.IsAnonymous ?? value)) ReviewExperiences.UseAudience(isAnonymous);
    }
  }

  public string DeclaredLanguage { get => declaredLanguage; set => SetDraftProperty(ref declaredLanguage, value); }

  public string TurnstileToken { get => turnstileToken; set => SetDraftProperty(ref turnstileToken, value); }

  /// <summary>Empty writes a free-form experience.</summary>
  public string ExperienceTemplateKey
  {
    get => experienceTemplateKey;
    set
    {
      if (IsPublishing || experiencePublished || (IsFollowUp && value != (followUp?.TemplateKey ?? ""))) return;
      if (!SetDraftProperty(ref experienceTemplateKey, value)) return;
      ReplaceFields();
      OnPropertyChanged(nameof(ExperienceTemplateIndex));
    }
  }

  internal string StructuredDataJson { get => structuredDataJson; set => SetDraftProperty(ref structuredDataJson, value); }

  public string HpWebsite { get => hpWebsite; set => SetDraftProperty(ref hpWebsite, value); }

  public string HpPhone { get => hpPhone; set => SetDraftProperty(ref hpPhone, value); }

  public string ReviewTopicId { get => reviewTopicId; set => SetDraftProperty(ref reviewTopicId, value); }

  public string ReviewRating { get => reviewRating; set => SetDraftProperty(ref reviewRating, value); }

  public string DiscussionCategoryTopicId
  {
    get => discussionCategoryTopicId;
    set => SetDraftProperty(ref discussionCategoryTopicId, value);
  }

  public string DiscussionCategoryHashtag
  {
    get => discussionCategoryHashtag;
    set => SetDraftProperty(ref discussionCategoryHashtag, value);
  }

  public string RelatedLinkIdentifier
  {
    get => relatedLinkIdentifier;
    set => SetDraftProperty(ref relatedLinkIdentifier, value);
  }

  public string ImageId { get => imageId; set => SetDraftProperty(ref imageId, value); }

  public string ImageCaption { get => imageCaption; set => SetDraftProperty(ref imageCaption, NormalizeCaption(value) ?? string.Empty); }

  public LoadState State
  {
    get => state;
    private set
    {
      if (SetProperty(ref state, value))
      {
        OnPropertyChanged(nameof(IsPublishing));
        OnPropertyChanged(nameof(HasError));
        OnValidationChanged();
      }
    }
  }

  public string? ErrorMessage
  {
    get => postingLimit is null ? errorMessage : PostingLimitMessage();
    private set
    {
      var hadLimit = postingLimit is not null;
      postingLimit = null;
      if (!SetProperty(ref errorMessage, value) && hadLimit) OnPropertyChanged(nameof(ErrorMessage));
      if (hadLimit) OnPropertyChanged(nameof(CanViewPlans));
    }
  }

  private bool SetDraftProperty<T>(ref T field, T value)
  {
    if (!SetProperty(ref field, value)) return false;
    OnValidationChanged();
    return true;
  }
}
