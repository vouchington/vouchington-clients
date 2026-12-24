using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public sealed record CommunityReviewNoticeKeys(UiMessageKey Title, UiMessageKey Description);

/// <summary>Tells the author why their community post is hidden from others.</summary>
public static class CommunityReviewNotice
{
  public const string PendingApproval = "pending_approval";
  public const string AutomodHeld = "automod_held";

  /// <summary>Null until the producer publishes the notice texts to .NET (#1068).</summary>
  public static CommunityReviewNoticeKeys? KeysFor(string state)
  {
    ArgumentNullException.ThrowIfNull(state);
    return null;
  }
}
