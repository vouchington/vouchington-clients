using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public sealed record CommunityReviewNoticeKeys(UiMessageKey Title, UiMessageKey Description);

/// <summary>Explains why the community post is unpublished.</summary>
public static class CommunityReviewNotice
{
  public const string Rejected = "community_rejected";
  public const string Removed = "community_removed";
  public const string AutomodHeld = "automod_held";

  public static bool IsReadOnly(string? state) => state is Rejected or Removed;

  /// <summary>An unknown state reads as waiting for approval, as on the web.</summary>
  public static CommunityReviewNoticeKeys KeysFor(string state)
  {
    ArgumentNullException.ThrowIfNull(state);
    return state switch
    {
      Rejected => new(UiMessageKey.ModerationNoticesCommunityRejectedTitle,
          UiMessageKey.ModerationNoticesCommunityRejectedDescription),
      Removed => new(UiMessageKey.ModerationNoticesCommunityRemovedTitle,
          UiMessageKey.ModerationNoticesCommunityRemovedDescription),
      AutomodHeld => new(UiMessageKey.ModerationNoticesCommunityAutomodHeldTitle,
          UiMessageKey.ModerationNoticesCommunityAutomodHeldDescription),
      _ => new(UiMessageKey.ModerationNoticesCommunityPendingApprovalTitle,
          UiMessageKey.ModerationNoticesCommunityPendingApprovalDescription),
    };
  }
}
