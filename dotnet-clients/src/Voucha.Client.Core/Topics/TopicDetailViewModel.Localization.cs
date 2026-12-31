using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Topics;

public sealed partial class TopicDetailViewModel
{
  private readonly IDisposable? localeSubscription;

  public string TopicFollowActionLabel => localization.Localize(IsFollowingTopic
      ? UiMessageKey.NativeDotnetDynamicUnfollowTopic
      : UiMessageKey.NativeDotnetDynamicFollowTopic);

  public string SourceFollowActionLabel => localization.Localize(IsFollowingSource
      ? UiMessageKey.NativeDotnetDynamicUnfollowSource
      : UiMessageKey.NativeDotnetDynamicFollowSource);

  public string TopicMuteActionLabel => localization.Localize(IsMutedTopic
      ? UiMessageKey.NativeDotnetDynamicUnmuteTopic
      : UiMessageKey.NativeDotnetDynamicMuteTopic);

  public string SourceMuteActionLabel => localization.Localize(IsMutedSource
      ? UiMessageKey.NativeDotnetDynamicUnmuteSource
      : UiMessageKey.NativeDotnetDynamicMuteSource);

  public string? LocalizedProvenanceLabel =>
      PublicProvenanceLabels.Resolve(isSourceDetail ? SourceProvenance : Topic?.Provenance, localization);

  public bool HasProvenance => LocalizedProvenanceLabel is not null;

  private Api.StaffContentProvenance? CurrentStaffProvenance =>
      isSourceDetail ? SourceStaffProvenance : Topic?.StaffProvenance;

  public string? StaffChannelLabel => StaffProvenanceLabels.Channel(CurrentStaffProvenance, IsStaffViewer, localization);
  public string? StaffClientLabel => StaffProvenanceLabels.Client(CurrentStaffProvenance, IsStaffViewer, true, localization);
  public string? StaffVerificationLabel => StaffProvenanceLabels.Verification(CurrentStaffProvenance, IsStaffViewer, true, localization);
  public bool HasStaffChannel => StaffChannelLabel is not null;
  public bool HasStaffClient => StaffClientLabel is not null;
  public bool HasStaffVerification => StaffVerificationLabel is not null;

  public void Dispose()
  {
    Deactivate();
    localeSubscription?.Dispose();
  }

  public void OnUiLocaleChanged()
  {
    NotifyCategoryCountsChanged();
    Parents.OnUiLocaleChanged();
    Children.OnUiLocaleChanged();
    Followers.OnUiLocaleChanged();
    OnPropertyChanged(nameof(TopicFollowActionLabel));
    OnPropertyChanged(nameof(SourceFollowActionLabel));
    OnPropertyChanged(nameof(TopicMuteActionLabel));
    OnPropertyChanged(nameof(SourceMuteActionLabel));
    OnPropertyChanged(nameof(SourceCrawlsContinuationErrorMessage));
    OnPropertyChanged(nameof(SourceCrawlHistoryAccessErrorMessage));
    OnPropertyChanged(nameof(SourceCrawlHistoryRequestErrorMessage));
    OnPropertyChanged(nameof(LocalizedTopicType));
    OnPropertyChanged(nameof(LocalizedProvenanceLabel));
    NotifyStaffProvenanceChanged();
  }
}
