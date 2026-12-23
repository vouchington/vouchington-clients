using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  private const string HeldState = "held";

  /// <summary>
  /// A held post's recent action takes a label only. The post itself is approved or rejected in the post queue.
  /// </summary>
  public Task<bool> LabelHeldAutomodActionAsync(
      string sourceKey,
      bool wrongHold,
      CancellationToken cancellationToken = default)
  {
    if (!Moderation.Any(row => string.Equals(row.HeldAutomodSourceKey, sourceKey, StringComparison.Ordinal)))
    {
      return Task.FromResult(false);
    }

    var request = new CommunityAutomodFeedbackRequest(wrongHold ? "false_positive" : "true_positive", "label_only");
    return MutateAndReloadSectionAsync(
        () => service.RecordAutomodFeedbackAsync(communityIdOrSlug, sourceKey, request, cancellationToken),
        cancellationToken,
        reload: token => LoadAutomodRecentActionsAsync(cancellationToken: token));
  }
}
