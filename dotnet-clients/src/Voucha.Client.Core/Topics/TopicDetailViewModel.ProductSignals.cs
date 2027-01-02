using Voucha.Client.Core.Support;
namespace Voucha.Client.Core.Topics;

public sealed partial class TopicDetailViewModel
{
  private bool isActive = true;
  private int activationVersion;
  private int loadVersion;
  private string? activeTopicIdOrSlug;
  private string? recordedTopicId;
  private string? recordedRssFeedId;

  public void Activate()
  {
    if (isActive) return;
    isActive = true;
    activationVersion++;
    recordedRssFeedId = null;
  }

  public void Deactivate()
  {
    Parents.Reset();
    Children.Reset();
    isActive = false;
    recordedTopicId = null;
    if (State == LoadState.Loading) State = LoadState.Idle;
    ResetRelationPreviews();
    Followers.Reset();
    activationVersion++;
    recordedRssFeedId = null;
  }

  private bool IsCurrentLoad(int activation, int load, CancellationToken cancellationToken) =>
      isActive && activation == activationVersion && load == loadVersion && !cancellationToken.IsCancellationRequested;

  private void RecordRssFeedViewOnce()
  {
    if (productSignals is null || SourceRssFeedId is not { Length: > 0 } feedId) return;
    if (recordedRssFeedId == feedId) return;
    recordedRssFeedId = feedId;
    productSignals.RecordRssFeedView(feedId);
  }
}
