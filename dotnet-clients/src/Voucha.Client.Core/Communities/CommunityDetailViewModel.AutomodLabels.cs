using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  private const string HeldState = "held";
  private const string ApprovedState = "approved";

  /// <summary>
  /// A held post's recent action takes a label only. The post itself is approved or rejected in the post queue.
  /// </summary>
  public Task<bool> LabelHeldAutomodActionAsync(
      string sourceKey,
      bool wrongHold,
      CancellationToken cancellationToken = default) =>
      LabelAutomodActionAsync(sourceKey, row => row.HeldAutomodSourceKey, wrongHold, cancellationToken);

  /// <summary>
  /// An approved post's recent action takes a label only. The post itself is removed from its own page.
  /// </summary>
  public Task<bool> LabelApprovedAutomodActionAsync(
      string sourceKey,
      bool wrongApproval,
      CancellationToken cancellationToken = default) =>
      LabelAutomodActionAsync(sourceKey, row => row.ApprovedAutomodSourceKey, wrongApproval, cancellationToken);

  private Task<bool> LabelAutomodActionAsync(
      string sourceKey,
      Func<CommunitySummaryRow, string?> awaitedKey,
      bool wrong,
      CancellationToken cancellationToken)
  {
    if (!Moderation.Any(row => string.Equals(awaitedKey(row), sourceKey, StringComparison.Ordinal)))
    {
      return Task.FromResult(false);
    }

    var request = new CommunityAutomodFeedbackRequest(wrong ? "false_positive" : "true_positive", "label_only");
    return MutateAndReloadSectionAsync(
        () => service.RecordAutomodFeedbackAsync(communityIdOrSlug, sourceKey, request, cancellationToken),
        cancellationToken,
        reload: token => LoadAutomodRecentActionsAsync(cancellationToken: token));
  }

  private static UiText AutomodStateText(string state) => state switch
  {
    HeldState => UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewActionWaitingForApproval9e3b7c25),
    ApprovedState => UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewActionApprovedByAutomod2c7f4b91),
    _ => UiText.ProtocolValue(state),
  };
}
