using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Topics;

public sealed partial class TopicFollowersViewModel
{
  /// <summary>Hidden while nothing is known, and when the server says exactly nobody.</summary>
  public bool IsVisible => HasPage
      ? !totalIsExact || total > 0 || positive?.Total > 0 || negative?.Total > 0
      : HasFailed;

  /// <summary>The positive and negative signal groups, in the web's order.</summary>
  public IReadOnlyList<TopicFollowVoteGroup> VoteGroups => positive is null || negative is null
      ? []
      : [
          VoteGroup(
              positive,
              UiMessageKey.ExtractedTopicsTopicFollowContextPositiveSignalsForThisTopicA4338781,
              UiMessageKey.ExtractedTopicsTopicFollowContextNoFollowedUsersLeftApositiveSignalForThis48c0c962),
          VoteGroup(
              negative,
              UiMessageKey.ExtractedTopicsTopicFollowContextNegativeSignalsForThisTopicD8ffd099,
              UiMessageKey.ExtractedTopicsTopicFollowContextNoFollowedUsersLeftAnegativeSignalForThisD22b1c9b),
        ];

  private int ShownCount => totalIsExact ? total : Math.Max(total, Users.Count);

  // An exact zero is shown as a count; a lower bound of zero says nothing.
  public bool HasCount => HasPage && (totalIsExact || ShownCount > 0);

  public string CountLabel => totalIsExact
      ? localization.FormatNumber(ShownCount)
      : localization.Format(UiMessageKey.ExtractedTopicsTopicFollowerSectionLowerBoundCount,
          ("count", localization.FormatNumber(ShownCount)));

  public bool HasNoMatchesYet => HasPage && !totalIsExact && Users.Count == 0;

  public bool HasNoFollowers => HasPage && totalIsExact && Users.Count == 0;

  /// <summary>Only an exact total says how many people the list leaves out.</summary>
  public string? FollowerOverflowLabel => HasPage && totalIsExact ? Overflow(total, Users.Count) : null;

  public bool HasFollowerOverflow => FollowerOverflowLabel is not null;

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

  private TopicFollowVoteGroup VoteGroup(TopicFollowVoteUsers group, UiMessageKey title, UiMessageKey empty) => new(
      localization.Localize(title),
      localization.FormatNumber(group.Total),
      group.Users.Select(user => TopicFollowerRow.From(user, localization)).ToList(),
      localization.Localize(empty),
      Overflow(group.Total, group.Users.Count));

  private string? Overflow(int count, int listed) => listed > 0 && count > listed
      ? localization.Format(
          UiMessageKey.ExtractedSocialFollowContextCardAndOverflowMore221c6bd9,
          ("overflow", localization.FormatNumber(count - listed)))
      : null;

  // An empty name refreshes every binding.
  private void NotifyChanged() => OnPropertyChanged(string.Empty);
}
