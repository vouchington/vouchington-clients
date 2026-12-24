using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public sealed record CommunityReviewNoticeKeys(UiMessageKey Title, UiMessageKey Description);

/// <summary>Tells the author why their community post is hidden from others.</summary>
public static class CommunityReviewNotice
{
  public const string AutomodHeld = "automod_held";

  /// <summary>An unknown state reads as waiting for approval, as on the web.</summary>
  public static CommunityReviewNoticeKeys KeysFor(string state)
  {
    ArgumentNullException.ThrowIfNull(state);
    return state == AutomodHeld
        ? new(
            UiMessageKey.ModerationNoticesCommunityAutomodHeldTitle,
            UiMessageKey.ModerationNoticesCommunityAutomodHeldDescription)
        : new(
            UiMessageKey.ModerationNoticesCommunityPendingApprovalTitle,
            UiMessageKey.ModerationNoticesCommunityPendingApprovalDescription);
  }
}
