using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.LandingPages;

public sealed partial class LandingPagesViewModel
{
  private UiMessageKey? itemConflict;

  public bool HasItemConflict => itemConflict.HasValue;
  public string? ItemConflictMessage => itemConflict is { } key ? localization.Localize(key) : null;

  private void SetItemConflict(UiMessageKey? key) =>
      SetPropertyAndNotify(ref itemConflict, key,
          [nameof(ItemConflictMessage), nameof(HasError), nameof(ErrorMessage)], nameof(HasItemConflict));

  private UiText ReportItemConflict(UiMessageKey key)
  {
    SetItemConflict(key);
    return UiText.Localized(key);
  }

  private UiText MutationError(Exception ex) => ex switch
  {
    VouchaApiException { ErrorCode: "LANDING_PAGE_ITEMS_CHANGED" } =>
        ReportItemConflict(UiMessageKey.SettingsContentChanged),
    VouchaApiException { ErrorCode: "LANDING_PAGE_SELECTION_UNAVAILABLE" } =>
        ReportItemConflict(UiMessageKey.SettingsEntryUnavailable),
    VouchaApiException { ErrorCode: "LANDING_PAGE_SLUG_TAKEN" } =>
        UiText.Localized(UiMessageKey.ExtractedApiLandingPageMessagesSlugTakenF237ba04),
    VouchaApiException api when IsItemLimitReached => UiText.Verbatim(api.ApiMessage ?? ex.Message),
    _ => UiText.Verbatim(ex.Message),
  };

  public void OnUiLocaleChanged()
  {
    OnPropertyChanged(nameof(ErrorMessage));
    OnPropertyChanged(nameof(ItemConflictMessage));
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
