using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Moderation;

public sealed partial class ReviewQueueViewModel
{
  public string? ExposureReviewedCount => HasExposureReviewedCount && exposureState is { } exposure
      ? localization.Format(
          exposure.CountCapped
              ? UiMessageKey.NativeModerationExposureReviewedCountCapped
              : UiMessageKey.NativeModerationExposureReviewedCount,
          ("count", exposure.Count))
      : null;

  public bool HasExposureReviewedCount => !isExposureStale && exposureState?.InCooldown == true;

  public ReviewQueueViewModel(
      IModerationService service,
      IUiLocalization? localization = null,
      IUiLocaleController? localeController = null)
      : this(
          service,
          exposureService: null,
          new AppConfig(new Uri(AppConfig.DefaultApiBaseUrl)),
          localization,
          localeController,
          utcNow: null,
          delay: null)
  {
  }

  public ReviewQueueViewModel(
      IModerationService service,
      IModerationExposureService exposureService,
      AppConfig appConfig,
      IUiLocalization? localization = null,
      IUiLocaleController? localeController = null)
      : this(
          service,
          exposureService ?? throw new ArgumentNullException(nameof(exposureService)),
          appConfig,
          localization,
          localeController,
          utcNow: null,
          delay: null)
  {
  }

  internal ReviewQueueViewModel(
      IModerationService service,
      IModerationExposureService? exposureService,
      AppConfig appConfig,
      IUiLocalization? localization,
      IUiLocaleController? localeController,
      Func<DateTimeOffset>? utcNow,
      Func<TimeSpan, CancellationToken, Task>? delay)
  {
    this.service = service ?? throw new ArgumentNullException(nameof(service));
    this.exposureService = exposureService;
    this.appConfig = appConfig ?? throw new ArgumentNullException(nameof(appConfig));
    this.localization = localization ?? UiLocalization.English;
    this.utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    this.delay = delay ?? Task.Delay;
    localeSubscription = localeController?.SubscribeLocaleChanges(this);
  }

  public void Dispose()
  {
    cooldownRefreshCancellation?.Cancel();
    cooldownRefreshCancellation?.Dispose();
    cooldownRefreshCancellation = null;
    localeSubscription?.Dispose();
  }

  public void OnUiLocaleChanged()
  {
    OnPropertyChanged(nameof(ErrorMessage));
    OnPropertyChanged(nameof(ExposureReviewedCount));
    Items = Items.ToArray();
  }

  private void NotifyExposureReviewedCount()
  {
    OnPropertyChanged(nameof(ExposureReviewedCount));
    OnPropertyChanged(nameof(HasExposureReviewedCount));
  }

  private void SetError(UiMessageKey? key)
  {
    if (errorMessageKey == key) return;
    errorMessageKey = key;
    OnPropertyChanged(nameof(ErrorMessage));
    OnPropertyChanged(nameof(HasError));
  }
}
