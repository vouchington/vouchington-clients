using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.LandingPages;

public sealed partial class LandingPagesViewModel
{
  private UiText MutationError(Exception ex) => ex switch
  {
    VouchaApiException { ErrorCode: "LANDING_PAGE_ITEMS_CHANGED" } =>
        UiText.Localized(UiMessageKey.SettingsContentChanged),
    VouchaApiException { ErrorCode: "LANDING_PAGE_SELECTION_UNAVAILABLE" } =>
        UiText.Localized(UiMessageKey.SettingsEntryUnavailable),
    VouchaApiException { ErrorCode: "LANDING_PAGE_SLUG_TAKEN" } =>
        UiText.Localized(UiMessageKey.ExtractedApiLandingPageMessagesSlugTakenF237ba04),
    VouchaApiException api when IsItemLimitReached => UiText.Verbatim(api.ApiMessage ?? ex.Message),
    _ => UiText.Verbatim(ex.Message),
  };

  public void OnUiLocaleChanged()
  {
    OnPropertyChanged(nameof(ErrorMessage));
    OnPropertyChanged(nameof(SelectedAnalyticsItemClicks));
    DraftItems = [.. DraftItems];
    ItemTypeOptions = [.. ItemTypeOptions];
    OnPropertyChanged(nameof(ItemTypeOptions));
    OnPropertyChanged(nameof(ItemLimitContext));
    NotifyPickerState();
  }

  public void Dispose()
  {
    analyticsPolling.Dispose();
    localeSubscription?.Dispose();
  }
}
