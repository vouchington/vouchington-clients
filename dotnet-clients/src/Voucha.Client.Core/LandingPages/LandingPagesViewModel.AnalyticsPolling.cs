using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.LandingPages;

public sealed partial class LandingPagesViewModel
{
  private readonly LandingPageAnalyticsPolling analyticsPolling;
  private LandingPageAnalyticsProgress analyticsProgress;

  public bool IsAnalyticsComputing => analyticsProgress == LandingPageAnalyticsProgress.Computing;

  public bool IsAnalyticsStillComputing => analyticsProgress == LandingPageAnalyticsProgress.StillComputing;

  public bool ShowsSelectedPageAnalyticsValues => SelectedPageAnalytics?.IsPending != true;

  public bool CanReloadAnalytics => IsAnalyticsStillComputing || HasSelectedPageAnalyticsError;

  /// <summary>Call when the screen appears.</summary>
  public void ResumeAnalyticsPolling() => analyticsPolling.Open();

  /// <summary>Call when the screen closes.</summary>
  public void StopAnalyticsPolling() => analyticsPolling.Close();

  private void SetAnalyticsProgress(LandingPageAnalyticsProgress value)
  {
    if (analyticsProgress == value) return;
    analyticsProgress = value;
    OnPropertyChanged(nameof(IsAnalyticsComputing));
    OnPropertyChanged(nameof(IsAnalyticsStillComputing));
    OnPropertyChanged(nameof(CanReloadAnalytics));
  }

  private async Task PollPendingAnalyticsAsync(
      string pageId,
      int requestGeneration,
      CancellationToken cancellationToken)
  {
    bool Owns() => !cancellationToken.IsCancellationRequested &&
        string.Equals(SelectedPage?.Id, pageId, StringComparison.Ordinal) &&
        selectedPageAnalyticsLoadGeneration == requestGeneration;

    SetAnalyticsProgress(LandingPageAnalyticsProgress.Computing);
    var outcome = await analyticsPolling.PollAsync(async token =>
    {
      try
      {
        var response = await service.FetchMyLandingPageAnalyticsAsync(pageId, token).ConfigureAwait(true);
        if (!Owns()) return false;
        SelectedPageAnalytics = response.Analytics;
        if (response.Analytics.IsPending) return true;
      }
      catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException ||
          (ex is OperationCanceledException && !token.IsCancellationRequested))
      {
        if (!Owns()) return false;
        SelectedPageAnalyticsError = ex.Message;
      }

      SetAnalyticsProgress(LandingPageAnalyticsProgress.Idle);
      return false;
    }, cancellationToken).ConfigureAwait(true);
    if (outcome is { } progress && Owns()) SetAnalyticsProgress(progress);
  }
}
