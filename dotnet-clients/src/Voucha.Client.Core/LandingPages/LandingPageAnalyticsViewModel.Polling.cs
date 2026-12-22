using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.LandingPages;

public sealed partial class LandingPageAnalyticsViewModel
{
  private LandingPageAnalyticsProgress progress;

  public bool IsAnalyticsComputing => progress == LandingPageAnalyticsProgress.Computing;

  public bool IsAnalyticsStillComputing => progress == LandingPageAnalyticsProgress.StillComputing;

  public bool HasReadyAnalytics => Analytics is { IsPending: false };

  public bool CanReloadAnalytics => IsAnalyticsStillComputing || !string.IsNullOrWhiteSpace(ErrorMessage);

  /// <summary>Call when the screen appears.</summary>
  public void ResumeAnalyticsPolling() => polling.Open();

  /// <summary>Call when the screen closes.</summary>
  public void StopAnalyticsPolling() => polling.Close();

  private void SetProgress(LandingPageAnalyticsProgress value)
  {
    if (progress == value) return;
    progress = value;
    OnPropertyChanged(nameof(IsAnalyticsComputing));
    OnPropertyChanged(nameof(IsAnalyticsStillComputing));
    OnPropertyChanged(nameof(CanReloadAnalytics));
  }

  private async Task PollPendingAsync(string username, string slug, CancellationToken cancellationToken)
  {
    SetProgress(LandingPageAnalyticsProgress.Computing);
    var outcome = await polling.PollAsync(async token =>
    {
      try
      {
        var response = await service.FetchAdminLandingPageAnalyticsAsync(username, slug, token).ConfigureAwait(true);
        if (token.IsCancellationRequested) return false;
        LandingPage = response.LandingPage;
        Analytics = response.Analytics;
        if (response.Analytics.IsPending) return true;
      }
      catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException ||
          (ex is OperationCanceledException && !token.IsCancellationRequested))
      {
        if (token.IsCancellationRequested) return false;
        ErrorMessage = ex.Message;
      }

      SetProgress(LandingPageAnalyticsProgress.Idle);
      return false;
    }, cancellationToken).ConfigureAwait(true);
    if (outcome is { } finished && !cancellationToken.IsCancellationRequested) SetProgress(finished);
  }
}
