using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Settings;

namespace Voucha.Client.App.Pages;

public sealed partial class SettingsPage
{
  private NotificationPreferencesViewModel notificationPreferences = null!;
  private readonly INotificationSettingsAccessibilityCoordinator notificationAccessibility = new RouteAccessibility();
  private bool isPageVisible;

  public bool NotificationSectionVisibleForTest => NotificationPreferencesSection.IsVisible;

  public Task ApplyAppearingNotificationRouteForTestAsync(
      NativeRouteMatch match, NotificationPreferencesViewModel preferences)
  {
    notificationPreferences = preferences;
    NotificationPreferencesSection.BindingContext = preferences;
    NotificationPreferencesSection.PreferenceChanged += OnNotificationPreferenceChanged;
    isPageVisible = true;
    return ApplyRouteMatchAsync(match);
  }

  private void UpdateBlueskySectionVisibility() { }

  private sealed class RouteAccessibility : INotificationSettingsAccessibilityCoordinator
  {
    public void Activate(VisualElement heading) { }
    public void Deactivate() { }
  }
}
