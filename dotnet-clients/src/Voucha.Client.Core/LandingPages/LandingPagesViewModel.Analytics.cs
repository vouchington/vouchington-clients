using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.LandingPages;

public sealed partial class LandingPagesViewModel
{
  private LandingPageAnalytics? selectedPageAnalytics;
  private string? selectedPageAnalyticsError;
  private LandingPageRow? analyticsPage;
  private bool analyticsPaidAccessRequired;
  private bool isLoadingAnalytics;
  private CancellationToken activeAnalyticsRequest;

  public bool IsLoadingAnalytics
  {
    get => isLoadingAnalytics;
    private set => SetProperty(ref isLoadingAnalytics, value);
  }

  public LandingPageAnalytics? SelectedPageAnalytics
  {
    get => selectedPageAnalytics;
    private set
    {
      if (SetProperty(ref selectedPageAnalytics, value))
      {
        OnPropertyChanged(nameof(HasSelectedPageAnalytics));
        OnPropertyChanged(nameof(SelectedAnalyticsItemClicks));
        OnPropertyChanged(nameof(ShowsSelectedPageAnalyticsValues));
      }
    }
  }

  public bool HasSelectedPageAnalytics => SelectedPageAnalytics is not null;

  public bool IsAnalyticsPaidAccessRequired
  {
    get => analyticsPaidAccessRequired;
    private set => SetProperty(ref analyticsPaidAccessRequired, value);
  }

  public LandingPageRow? AnalyticsPage
  {
    get => analyticsPage;
    private set
    {
      if (SetProperty(ref analyticsPage, value)) OnPropertyChanged(nameof(HasSelectedPageAnalyticsSection));
    }
  }

  public IReadOnlyList<LandingPageItemClickRow> SelectedAnalyticsItemClicks =>
      SelectedPageAnalytics?.ItemClicks.Select(item =>
          LandingPageItemClickRow.From(item, localization)).ToArray() ?? [];

  public bool HasSelectedPageAnalyticsSection => AnalyticsPage is not null;

  public string? SelectedPageAnalyticsError
  {
    get => selectedPageAnalyticsError;
    private set
    {
      if (SetProperty(ref selectedPageAnalyticsError, value))
      {
        OnPropertyChanged(nameof(HasSelectedPageAnalyticsError));
        OnPropertyChanged(nameof(CanReloadAnalytics));
      }
    }
  }

  public bool HasSelectedPageAnalyticsError => !string.IsNullOrWhiteSpace(SelectedPageAnalyticsError);

  private void ClearSelectedPageAnalytics()
  {
    analyticsPolling.Cancel();
    SetAnalyticsProgress(LandingPageAnalyticsProgress.Idle);
    IsLoadingAnalytics = false;
    AnalyticsPage = null;
    IsAnalyticsPaidAccessRequired = false;
    SelectedPageAnalytics = null;
    SelectedPageAnalyticsError = null;
  }

  public Task LoadSelectedAnalyticsAsync(CancellationToken cancellationToken = default) =>
      LoadAnalyticsAsync(SelectedPage is { } page ? LandingPageRow.FromPage(page) : null, cancellationToken);

  // A row can show its own analytics without replacing the page or draft open in the editor.
  public async Task LoadAnalyticsAsync(LandingPageRow? page, CancellationToken cancellationToken = default)
  {
    ClearSelectedPageAnalytics();
    if (page is null) return;

    AnalyticsPage = page;
    IsLoadingAnalytics = true;
    cancellationToken = analyticsPolling.Begin(cancellationToken);
    activeAnalyticsRequest = cancellationToken;
    try
    {
      var response = await service.FetchMyLandingPageAnalyticsAsync(page.Id, cancellationToken).ConfigureAwait(true);
      if (cancellationToken.IsCancellationRequested) return;

      IsLoadingAnalytics = false;
      SelectedPageAnalytics = response.Analytics;
      if (response.Analytics.IsPending)
      {
        await PollPendingAnalyticsAsync(page.Id, cancellationToken).ConfigureAwait(true);
      }
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
    }
    catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or OperationCanceledException)
    {
      if (!cancellationToken.IsCancellationRequested) ShowAnalyticsError(ex);
    }
    finally
    {
      if (cancellationToken.IsCancellationRequested && activeAnalyticsRequest == cancellationToken)
      {
        ClearSelectedPageAnalytics();
      }
    }
  }

  private void ShowAnalyticsError(Exception exception)
  {
    IsLoadingAnalytics = false;
    if (exception is HttpRequestException { StatusCode: HttpStatusCode.Forbidden })
    {
      SelectedPageAnalytics = null;
      IsAnalyticsPaidAccessRequired = true;
      return;
    }
    SelectedPageAnalyticsError = exception is HttpRequestException { StatusCode: HttpStatusCode.NotFound }
        ? localization.Localize(UiMessageKey.NativeDotnetGrowthUnavailable)
        : exception.Message;
  }
}
