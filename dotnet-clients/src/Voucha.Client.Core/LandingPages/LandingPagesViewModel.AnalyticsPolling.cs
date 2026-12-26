using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.LandingPages;

public sealed partial class LandingPagesViewModel
{
  private readonly LandingPageAnalyticsPolling analyticsPolling;
  private LandingPageAnalyticsProgress analyticsProgress;

  public bool IsAnalyticsComputing => analyticsProgress == LandingPageAnalyticsProgress.Computing;

  public bool IsAnalyticsStillComputing => analyticsProgress == LandingPageAnalyticsProgress.StillComputing;

  public bool ShowsSelectedPageAnalyticsValues => SelectedPageAnalytics is { IsPending: false };

  public bool CanReloadAnalytics => IsAnalyticsStillComputing || HasSelectedPageAnalyticsError;

  /// <summary>Call when the screen appears.</summary>
  public void ResumeAnalyticsPolling() => analyticsPolling.Open();

  /// <summary>Call when the screen closes.</summary>
  public void StopAnalyticsPolling()
  {
    // Relinquish the request before cancellation so its cleanup leaves the row for the next appearance.
    activeAnalyticsRequest = default;
    analyticsPolling.Close();
    IsLoadingAnalytics = false;
    SetAnalyticsProgress(LandingPageAnalyticsProgress.Idle);
  }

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
      CancellationToken cancellationToken)
  {
    SetAnalyticsProgress(LandingPageAnalyticsProgress.Computing);
    var outcome = await analyticsPolling.PollAsync(async token =>
    {
      try
      {
        var response = await service.FetchMyLandingPageAnalyticsAsync(pageId, token).ConfigureAwait(true);
        if (token.IsCancellationRequested) return false;
        SelectedPageAnalytics = response.Analytics;
        if (response.Analytics.IsPending) return true;
      }
      catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException ||
          (ex is OperationCanceledException && !token.IsCancellationRequested))
      {
        if (token.IsCancellationRequested) return false;
        ShowAnalyticsError(ex);
      }

      SetAnalyticsProgress(LandingPageAnalyticsProgress.Idle);
      return false;
    }, cancellationToken).ConfigureAwait(true);
    if (outcome is { } progress && !cancellationToken.IsCancellationRequested) SetAnalyticsProgress(progress);
  }
}
