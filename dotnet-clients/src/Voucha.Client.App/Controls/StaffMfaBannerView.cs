using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Controls;

/// <summary>
/// Tells site staff why their staff tools are missing: the API leaves the role out of a session
/// that has no verified second factor.
/// </summary>
internal sealed class StaffMfaBannerView : ContentView
{
  public const string SettingsTargetPath = "/my/identity";

  private readonly ISessionStore sessionStore;
  private readonly SessionChangedSubscription subscription = new();

  public StaffMfaBannerView(ISessionStore sessionStore, Func<string, Task> openPathAsync)
  {
    this.sessionStore = sessionStore;
    var title = Text(UiMessageKey.SharedStaffMfaBannerTitle, "staff-mfa-banner-title");
    title.FontAttributes = FontAttributes.Bold;
    SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level2);
    var link = new Button { AutomationId = "staff-mfa-banner-link", HorizontalOptions = LayoutOptions.Start };
    link.SetDynamicResource(Button.TextProperty, UiMessageKey.SharedStaffMfaBannerLink.Value);
    link.Clicked += (_, _) => _ = openPathAsync(SettingsTargetPath);
    Content = new VerticalStackLayout
    {
      Padding = 12,
      Spacing = 4,
      Children = { title, Text(UiMessageKey.SharedStaffMfaBannerBody, "staff-mfa-banner-body"), link },
    };
    AutomationId = "staff-mfa-banner";
    Attach();
  }

  public void Attach()
  {
    subscription.TryAttach(sessionStore, OnSessionChanged);
    Render();
  }

  public void Detach() => subscription.TryDetach(sessionStore, OnSessionChanged);

  private void OnSessionChanged(object? sender, SessionChangedEventArgs args)
  {
    if (Dispatcher.IsDispatchRequired) Dispatcher.Dispatch(Render);
    else Render();
  }

  // Reads the live session, not the event's snapshot, so a late dispatch cannot restore an old account.
  private void Render() => IsVisible = sessionStore.Current.IsStaffMfaRequired;

  private static Label Text(UiMessageKey key, string automationId)
  {
    var label = new Label { AutomationId = automationId };
    label.SetDynamicResource(Label.TextProperty, key.Value);
    return label;
  }
}
