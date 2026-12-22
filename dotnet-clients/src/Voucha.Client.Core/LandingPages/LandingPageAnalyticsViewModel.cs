using Voucha.Client.Core.Api;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.LandingPages;

public sealed partial class LandingPageAnalyticsViewModel :
    ObservableObject,
    IDisposable,
    IUiLocaleChangeListener
{
  private readonly ILandingPagesService service;
  private LandingPage? landingPage;
  private LandingPageAnalytics? analytics;
  private LoadState state = LoadState.Idle;
  private string? errorMessage;
  private readonly IUiLocalization localization;
  private readonly IDisposable? localeSubscription;
  private readonly LandingPageAnalyticsPolling polling;
  private int loadGeneration;

  public LandingPageAnalyticsViewModel(
      ILandingPagesService service,
      IUiLocalization? localization = null,
      IUiLocaleController? localeController = null,
      Func<TimeSpan, CancellationToken, Task>? delay = null)
  {
    polling = new(delay);
    this.service = service ?? throw new ArgumentNullException(nameof(service));
    this.localization = localization ?? UiLocalization.English;
    localeSubscription = localeController?.SubscribeLocaleChanges(this);
  }

  public LandingPage? LandingPage
  {
    get => landingPage;
    private set
    {
      if (SetProperty(ref landingPage, value))
      {
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageSlug));
      }
    }
  }

  public LandingPageAnalytics? Analytics
  {
    get => analytics;
    private set
    {
      if (SetProperty(ref analytics, value))
      {
        OnPropertyChanged(nameof(HasAnalytics));
        OnPropertyChanged(nameof(LocalizedItemClicks));
        OnPropertyChanged(nameof(HasReadyAnalytics));
      }
    }
  }

  public LoadState State
  {
    get => state;
    private set
    {
      if (SetProperty(ref state, value))
      {
        OnPropertyChanged(nameof(IsLoading));
      }
    }
  }

  public bool IsLoading => State == LoadState.Loading;

  public string? ErrorMessage
  {
    get => errorMessage;
    private set
    {
      if (SetProperty(ref errorMessage, value)) OnPropertyChanged(nameof(CanReloadAnalytics));
    }
  }

  public bool HasAnalytics => Analytics is not null;

  public IReadOnlyList<LandingPageItemClickRow> LocalizedItemClicks =>
      Analytics?.ItemClicks.Select(item =>
          LandingPageItemClickRow.From(item, localization)).ToArray() ?? [];

  public string PageTitle => LandingPage?.Title
      ?? localization.Localize(UiMessageKey.NativeDotnetDynamicLandingPage);

  public string PageSlug => LandingPage?.Slug ?? string.Empty;

  public async Task LoadAsync(string username, string slug, CancellationToken cancellationToken = default)
  {
    // A load that closing the screen cancelled must not block the one that reappearing starts.
    if (IsLoading && polling.IsActive) return;
    var generation = ++loadGeneration;
    cancellationToken = polling.Begin(cancellationToken);
    SetProgress(LandingPageAnalyticsProgress.Idle);
    State = LoadState.Loading;
    ErrorMessage = null;
    LandingPage = null;
    Analytics = null;

    try
    {
      var response = await service.FetchAdminLandingPageAnalyticsAsync(username, slug, cancellationToken).ConfigureAwait(true);
      if (generation != loadGeneration) return;
      LandingPage = response.LandingPage;
      Analytics = response.Analytics;
      State = LoadState.Loaded;
      if (response.Analytics.IsPending)
      {
        await PollPendingAsync(username, slug, cancellationToken).ConfigureAwait(true);
      }
    }
    catch (OperationCanceledException)
    {
      if (generation == loadGeneration) State = LoadState.Idle;
    }
    catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException)
    {
      if (generation != loadGeneration) return;
      ErrorMessage = ex.Message;
      State = LoadState.Error;
    }
  }

  public void OnUiLocaleChanged()
  {
    OnPropertyChanged(nameof(PageTitle));
    OnPropertyChanged(nameof(Analytics));
    OnPropertyChanged(nameof(LocalizedItemClicks));
  }

  public void Dispose()
  {
    polling.Dispose();
    localeSubscription?.Dispose();
  }
}
