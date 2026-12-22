using System.Text.Json.Serialization;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public static class PostComposeTypes
{
  public const string Discussion = "discussion";
  public const string Review = "review";
  public const string Experience = "experience";
  public const string Link = "link";
  public const string Article = "article";
  public const string Blog = "blog_post";

  public static readonly string[] CommunityTypes = [Discussion, Review, Experience];
  public static readonly string[] NonAdminTypes = [Discussion, Review, Experience, Link];
  public static readonly string[] AdminTypes = [Discussion, Review, Experience, Link, Article, Blog];
}

public sealed record PostComposeTopicRatingDraft(string TopicId, int Rating);

public enum PostComposeCategoryKind
{
  Topic,
  Hashtag,
}

public sealed record PostComposeCategoryDraft(PostComposeCategoryKind Kind, string Value)
{
  public string UserContentValue => Value;
}

public sealed record PostComposeImageDraft(
    string ImageId,
    int OrderIndex,
    string? Caption = null,
    bool IsUploading = false,
    double? UploadProgress = null,
    string? UploadError = null,
    IUiLocalization? Localization = null,
    [property: JsonIgnore] ReadOnlyMemory<byte>? LocalPreviewBytes = null,
    [property: JsonIgnore] bool PreviewUnavailable = false)
{
  public string DisplayLabel => (Localization ?? UiLocalization.English).Format(
      UiMessageKey.NativeDotnetPostsImageNumber,
      ("count", OrderIndex + 1));

  public bool HasUploadError => !string.IsNullOrWhiteSpace(UploadError);

  public bool HasLocalPreview => LocalPreviewBytes is { Length: > 0 };

  public bool HasUploadedPreviewUnavailable => PreviewUnavailable && IsReady;

  [JsonIgnore]
  public string PreviewUnavailableMessage => (Localization ?? UiLocalization.English).Localize(
      UiMessageKey.ImagesUploadPreviewUnavailable);

  public bool IsReady => !IsUploading && !HasUploadError;
}

public sealed record PostComposeRelatedUrlDraft(string Identifier);

public sealed record PostComposeValidation(
    bool CanPublish,
    string? Message = null,
    bool RequiresCaptcha = false);
