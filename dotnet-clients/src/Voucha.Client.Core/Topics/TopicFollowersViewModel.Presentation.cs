using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Topics;

public sealed partial class TopicFollowersViewModel
{
  /// <summary>Hidden while nothing is known, and when the server says exactly nobody.</summary>
  public bool IsVisible => HasPage ? !totalIsExact || total > 0 : HasFailed;

  private int ShownCount => totalIsExact ? total : Math.Max(total, Users.Count);

  public bool HasCount => HasPage && ShownCount > 0;

  public string CountLabel => totalIsExact
      ? localization.FormatNumber(ShownCount)
      : localization.Format(UiMessageKey.ExtractedTopicsTopicFollowerSectionLowerBoundCount,
          ("count", localization.FormatNumber(ShownCount)));

  public bool HasNoMatchesYet => HasPage && Users.Count == 0;

  public bool CanKeepLooking => HasPage && !totalIsExact && nextCursor is not null && Users.Count < PreviewSize;

  public bool HasAction => HasFailed || CanKeepLooking;

  public bool CanRunAction => HasAction && !IsLoading;

  public string ActionLabel => localization.Localize(HasFailed
      ? UiMessageKey.NativeCommonRetry
      : UiMessageKey.ExtractedTopicsTopicFollowerSectionKeepLooking);

  public void OnUiLocaleChanged()
  {
    // Bound buttons keep their text while the list is the same instance.
    Users = Users.ToArray();
    NotifyChanged();
  }

  // An empty name refreshes every binding.
  private void NotifyChanged() => OnPropertyChanged(string.Empty);
}
