using Voucha.Client.Core.Api;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.ExperienceSeries;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

public sealed record CommunityMemberRow(
    string Id,
    string UserId,
    UiText NameText,
    string ProtocolRole,
    DateTimeOffset? CreatedAt,
    UiText RoleText,
    IUiLocalization Localization,
    TopicImagePlacement? ProfileImagePlacement = null)
{
  public string DisplayName => Localization.Resolve(NameText);
  public string Role => Localization.Resolve(RoleText);

  public static CommunityMemberRow FromMember(
      CommunityMember member,
      PublicUser? user,
      IUiLocalization? localization = null)
  {
    ArgumentNullException.ThrowIfNull(member);
    return new(
        member.Id,
        member.UserId,
        AccountNames.Member(user),
        member.Role,
        member.CreatedAt,
        UiTaxonomy.CommunityMemberRole(member.Role),
        localization ?? UiLocalization.English,
        user?.ProfileImagePlacement);
  }
}

public sealed record CommunityPostRow(
    string Id,
    string Title,
    string ProtocolPostType,
    DateTimeOffset? CreatedAt,
    int ReplyCount,
    UiText PostTypeText,
    IUiLocalization Localization,
    UrlEmbedPreview? EmbedPreview = null,
    string? DeclaredLanguage = null,
    string? DetectedLanguage = null,
    bool HasAuthoredTitle = false,
    StaffContentProvenance? StaffProvenance = null)
{
  public bool ReplyCountCapped { get; init; }
  private IReadOnlyList<ExperienceSeriesMember>? SeriesPreview { get; init; }

  public IReadOnlyList<ExperienceSeriesLinkRow> SeriesLatest =>
      SeriesPreview?.Any(member => member.Id != Id) == true
          ? ExperienceSeriesLinkRow.From(SeriesPreview, Localization, Id)
          : [];

  public bool ProofVerified { get; init; }
  public string? ProofVerifiedLabel => ProofVerified ? Localization.Localize(UiMessageKey.SharedProofVerified) : null;

  public string PostType => Localization.Resolve(PostTypeText);

  public AuthoredContentLanguage ContentLanguage => AuthoredContentLanguage.Resolve(DeclaredLanguage, DetectedLanguage);
  public string? TitleFlowDirection => HasAuthoredTitle ? ContentLanguage.Direction?.ToString() : null;

  public string? StaffChannelLabel(bool isStaffViewer) =>
      StaffProvenanceLabels.Channel(StaffProvenance, isStaffViewer, Localization);

  public static CommunityPostRow FromPost(
      Post post,
      PostMetrics? metrics,
      IUiLocalization? localization) =>
      FromPost(post, metrics, embed: null, localization);

  public static CommunityPostRow FromPost(
      Post post,
      PostMetrics? metrics,
      UrlEmbed? embed = null,
      IUiLocalization? localization = null)
  {
    ArgumentNullException.ThrowIfNull(post);
    return new(
        post.Id,
        TrimmedText.NonEmpty(post.Title) ?? TrimmedText.NonEmpty(post.Slug) ?? post.Id,
        post.PostType ?? "post",
        post.CreatedAt,
        metrics?.Count.Descendants ?? 0,
        UiTaxonomy.PostType(post.PostType),
        localization ?? UiLocalization.English,
        UrlEmbedPreviews.From(embed), TrimmedText.NonEmpty(post.Title) is null ? null : post.DeclaredLanguage,
        TrimmedText.NonEmpty(post.Title) is null ? null : post.LinguaRsDetectedLanguage,
        HasAuthoredTitle: TrimmedText.NonEmpty(post.Title) is not null,
        StaffProvenance: post.StaffProvenance)
    {
      ReplyCountCapped = metrics?.CountCapped.Descendants == true,
      ProofVerified = post is { ProofVerified: true, DeletedAt: null, PlaceholderState: null, ClearanceStatus: not "rejected" },
      SeriesPreview = post is { DeletedAt: null, PlaceholderState: null, ClearanceStatus: not "rejected" }
          ? post.ExperienceSeriesPreview
          : null,
    };
  }
}
