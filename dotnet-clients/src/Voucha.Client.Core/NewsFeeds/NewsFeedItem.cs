using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Content;

namespace Voucha.Client.Core.NewsFeeds;

public sealed record NewsFeedItem(
    string Id,
    string Title,
    string Source,
    string Summary,
    Uri? Link,
    DateTimeOffset PublishedAt,
    NewsFeedItemKind Kind = NewsFeedItemKind.Article,
    string? TopicId = null,
    bool IsFollowingSource = false,
    bool IsFollowingTopic = false,
    bool IsMutedSource = false,
    bool IsMutedTopic = false,
    bool IsSaved = false,
    bool IsHidden = false,
    bool IsRead = false,
    double? VoteScoreNet = null,
    int? VoteCountUp = null,
    int? VoteCountDown = null,
    Api.ElectionVoteChoice? CurrentVoteChoice = null,
    Uri? MediaUrl = null,
    Uri? ThumbnailUrl = null,
    string? ProtocolMediaType = null,
    string? VideoPlatform = null,
    string? VideoId = null,
    int? DurationSeconds = null,
    string? StoryId = null,
    string? StoryPostId = null,
    bool IsStartingStoryDiscussion = false,
    UrlEmbedPreview? EmbedPreview = null,
    IUiLocalization? Localization = null,
    StoryRelatedArticles? StoryArticles = null,
    string? DeliveryId = null,
    Api.PublicContentProvenance? Provenance = null,
    Api.StaffContentProvenance? StaffProvenance = null,
    bool IsStaffViewer = false,
    Api.HackerNewsReferences? HackerNewsReferences = null)
{
  public bool HasDuration => DurationSeconds is > 0;

  public string? DurationText => DurationSeconds is > 0 and int seconds
      ? seconds >= 3600
          ? FormattableString.Invariant($"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}")
          : FormattableString.Invariant($"{seconds / 60}:{seconds % 60:00}")
      : null;

  public NewsReadStatus ReadStatus { get; private init; } = new(IsRead, Localization);

  public bool IsRead
  {
    get => ReadStatus.IsRead;
    init => ReadStatus = new(value, Localization);
  }

  public string? InlineHtml { get; init; }
  public string ReadingSummary => L.Resolve(UiText.ExternalContent(Summary));
  public bool HasReadingContent => !string.IsNullOrWhiteSpace(Summary) || NativeHtmlRenderer.Parse(InlineHtml).Blocks.Count > 0;

  public string FeedRowId => DeliveryId ?? Id;

  internal FeedShare? Share { get; init; }
  public ReportableNote? ReportTarget => Share?.ReportTarget;
  public bool HasShareByline => Share is not null;
  public string? ShareByline => Share is { } share ? L.Resolve(share.Byline) : null;
  public bool HasShareNote => Share?.Note is not null;
  public string? ShareNote => Share?.Note is { } note ? L.Resolve(note) : null;

  public bool IsSource => Kind == NewsFeedItemKind.Source;

  public string? LocalizedProvenanceLabel => PublicProvenanceLabels.Resolve(Provenance, L);

  public bool HasProvenance => LocalizedProvenanceLabel is not null;

  public string? StaffChannelLabel => StaffProvenanceLabels.Channel(StaffProvenance, IsStaffViewer, L);

  public bool HasStaffChannel => IsSource && StaffChannelLabel is not null;

  public bool IsArticle => Kind == NewsFeedItemKind.Article;

  public bool IsMedia => Kind == NewsFeedItemKind.Media;

  public bool HasItemActions => IsArticle || IsMedia;

  public bool IsAudioMedia =>
      IsMedia &&
      IsProtocolMediaType(ProtocolMediaType, "audio");

  public bool IsVideoMedia =>
      IsMedia &&
      !IsAudioMedia &&
      (IsProtocolMediaType(ProtocolMediaType, "video") ||
       !string.IsNullOrWhiteSpace(VideoPlatform) ||
       !string.IsNullOrWhiteSpace(VideoId));

  public bool HasTopic => !string.IsNullOrWhiteSpace(TopicId);

  public bool HasVoteCounts => VoteCountUp is not null || VoteCountDown is not null;

  // Video plays only from the server-resolved URL embed, never from the item's enclosure or media content.
  public bool HasDirectPlayback => MediaUrl is not null && !IsVideoMedia;

  public bool CanOpenExternally => Link is not null && EmbedPreview?.HasSource != true;

  public bool IsEmbedOnlyVideo => IsVideoMedia && !HasDirectPlayback;

  public bool IsEmbedOnlyVideoUnavailable => IsEmbedOnlyVideo && EmbedPreview?.CanPlay != true;

  public bool HasExternalAudioFallback => IsAudioMedia && !HasDirectPlayback && Link is not null;

  public bool HasMediaPlayback => IsMedia && (HasDirectPlayback || HasExternalAudioFallback);

  public bool CanStartStoryDiscussion =>
      IsArticle && StoryId is not null && StoryArticles is { } related && (related.HasItems || related.HasMore) && StoryPostId is null && !IsStartingStoryDiscussion;

  public bool HasRelatedArticles => StoryArticles?.HasItems == true;

  public bool CanOpenStoryDiscussion => IsArticle && !string.IsNullOrWhiteSpace(StoryPostId);

  internal static bool IsProtocolMediaType(string? mediaType, string mediaKind) =>
      mediaType?.Trim().StartsWith($"{mediaKind}/", StringComparison.OrdinalIgnoreCase) == true ||
      string.Equals(mediaType?.Trim(), mediaKind, StringComparison.OrdinalIgnoreCase);

  public HackerNewsPresentation HackerNews => new(HackerNewsReferences, L);

  private IUiLocalization L => Localization ?? UiLocalization.English;

  public string LocalizedMediaType =>
      L.Resolve(UiTaxonomy.MediaType(ProtocolMediaType));

  public string SourceFollowActionLabel => L.Localize(IsFollowingSource ? UiMessageKey.NativeDotnetDynamicUnfollowSource : UiMessageKey.NativeDotnetDynamicFollowSource);

  public string TopicFollowActionLabel => L.Localize(IsFollowingTopic ? UiMessageKey.NativeDotnetDynamicUnfollowTopic : UiMessageKey.NativeDotnetDynamicFollowTopic);

  public string SourceMuteActionLabel => L.Localize(IsMutedSource ? UiMessageKey.NativeDotnetDynamicUnmuteSource : UiMessageKey.NativeDotnetDynamicMuteSource);

  public string TopicMuteActionLabel => L.Localize(IsMutedTopic ? UiMessageKey.NativeDotnetDynamicUnmuteTopic : UiMessageKey.NativeDotnetDynamicMuteTopic);

  public string SaveActionLabel => L.Localize(IsSaved ? UiMessageKey.NativeDotnetDynamicUnsave : UiMessageKey.NativeDotnetDynamicSave);

  public string HideActionLabel => L.Localize(IsHidden ? UiMessageKey.NativeDotnetDynamicUnhide : UiMessageKey.NativeDotnetDynamicHide);

  public string ReadActionLabel => ReadStatus.Label;

  public string StoryDiscussionActionLabel => L.Localize(IsStartingStoryDiscussion ? UiMessageKey.NativeDotnetDynamicCreating : UiMessageKey.NativeDotnetDynamicDiscussStory);
}

public enum NewsFeedItemKind
{
  Article,
  Media,
  Source,
  Automatic,
}
