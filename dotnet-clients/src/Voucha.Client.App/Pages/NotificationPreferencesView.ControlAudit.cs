#if DEBUG
using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Voucha.Client.App.Pages;

public sealed partial class NotificationPreferencesView
{
  partial void InitializeControlAudit()
  {
    PropertyChanged += OnAuditPropertyChanged;
    EngagementSwitch.PropertyChanged += OnAuditPropertyChanged;
    ModerationSwitch.PropertyChanged += OnAuditPropertyChanged;
    ScheduleControls.PropertyChanged += OnAuditPropertyChanged;
    DaysControls.PropertyChanged += OnAuditPropertyChanged;
    ParentChanged += OnAuditParentChanged;
    AuditPicker(NewsPicker, "news_digest_frequency", () => Value(NewsPicker));
    AuditPicker(CommunityPicker, "community_digest_frequency", () => Value(CommunityPicker));
    AuditPicker(CadencePicker, "moderation_email_cadence", () => Value(CadencePicker));
#if MACCATALYST
    TimezonePicker.HandlerChanged += (_, _) =>
    {
      if (TimezonePicker.Handler?.PlatformView is UIKit.UITextField field)
        field.EditingDidBegin += OnTimezoneEditingBegan;
    };
    TimezonePicker.HandlerChanging += (_, args) =>
    {
      if (args.OldHandler?.PlatformView is UIKit.UITextField field)
        field.EditingDidBegin -= OnTimezoneEditingBegan;
      timezoneWheel = null;
    };
#else
    TimezonePicker.Focused += (_, _) => RecordTimezoneWheel("wheel-focused");
#endif
    TimezonePicker.PropertyChanging += (_, args) =>
    {
      if (TimezonePicker.IsFocused && args.PropertyName == nameof(Picker.ItemsSource))
        RecordTimezoneWheel("wheel-before-rebind");
    };
    TimezonePicker.Unfocused += (_, _) => RecordTimezoneWheel("wheel-unfocused");
    AuditPicker(TimezonePicker, "moderation_email_timezone", () => TimezonePicker.SelectedItem as string);
  }

#if MACCATALYST
  private UIKit.UIPickerView? timezoneWheel;

  private void OnTimezoneEditingBegan(object? sender, EventArgs args)
  {
    if (CatalystGuiAudit.Current is null || sender is not UIKit.UITextField field) return;
    // MAUI's Catalyst handler schedules an action sheet in EditingDidBegin. Read it
    // after that presentation and keep the wheel until Unfocused, after dismissal.
    field.BeginInvokeOnMainThread(() =>
    {
      if (!TimezonePicker.IsFocused || !ReferenceEquals(TimezonePicker.Handler?.PlatformView, field)) return;
      var controller = field.Window?.RootViewController;
      while (controller?.PresentedViewController is { } presented) controller = presented;
      timezoneWheel = controller is UIKit.UIAlertController alert
          ? alert.View?.Subviews.OfType<UIKit.UIPickerView>().FirstOrDefault(
              wheel => wheel.Model is Microsoft.Maui.Handlers.PickerSource source && ReferenceEquals(source.Handler, TimezonePicker.Handler))
          : null;
      RecordTimezoneWheel("wheel-focused");
      timezoneWheelMotion = null;
      if (timezoneWheel is { } presentedWheel) ObserveTimezoneSelection(presentedWheel);
    });
  }

  // Catalyst Done commits PickerSource.SelectedIndex. UIKit's current row can
  // change before it calls PickerSource.Selected at the end of the gesture.
  private void ObserveTimezoneSelection(UIKit.UIPickerView wheel)
  {
    if (!ReferenceEquals(timezoneWheel, wheel) || !TimezonePicker.IsFocused ||
        CatalystGuiAudit.Current is not { } audit ||
        wheel.Model is not Microsoft.Maui.Handlers.PickerSource source ||
        !ReferenceEquals(source.Handler, TimezonePicker.Handler)) return;

    RecordTimezoneMotion(audit, wheel, source);
    var row = source.SelectedIndex;
    if (row >= 0 && row != TimezonePicker.SelectedIndex && row < TimezonePicker.Items.Count &&
        wheel.NumberOfComponents > 0 && wheel.SelectedRowInComponent(0) == row)
    {
      audit.PickerEvent("moderation_email_timezone", "wheel-ready", TimezonePicker.Items[row]);
      return;
    }

    Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), () => ObserveTimezoneSelection(wheel));
  }
#endif

  // Read UIKit independently of the MAUI selection that commits on Done.
  // Missing native state must not be reported as an unchanged wheel.
  private void RecordTimezoneWheel(string kind)
  {
    if (CatalystGuiAudit.Current is not { } audit) return;
    string? row = null;
#if MACCATALYST
    if (timezoneWheel is { NumberOfComponents: > 0 } wheel)
      row = wheel.SelectedRowInComponent(0).ToString(CultureInfo.InvariantCulture);
    if (kind == "wheel-unfocused") timezoneWheel = null;
#endif
    audit.PickerEvent("moderation_email_timezone", kind, row);
  }

  // A picker saves on Done. Recording its commit and its close tells a lost Done,
  // a wheel that did not move, and a committed value that sent no PATCH apart.
  private static void AuditPicker(Picker picker, string field, Func<string?> value)
  {
    picker.SelectedIndexChanged += (_, _) => CatalystGuiAudit.Current?.PickerEvent(field, "selected", value());
    picker.Unfocused += (_, _) => CatalystGuiAudit.Current?.PickerEvent(field, "closed", value());
  }

  private readonly List<VisualElement> auditedAncestors = [];

  private void OnAuditParentChanged(object? sender, EventArgs args)
  {
    foreach (var ancestor in auditedAncestors)
    {
      ancestor.PropertyChanged -= OnAuditPropertyChanged;
      ancestor.ParentChanged -= OnAuditParentChanged;
    }
    auditedAncestors.Clear();
    for (Element? parent = Parent; parent is not null; parent = parent.Parent)
    {
      if (parent is not VisualElement visual) continue;
      auditedAncestors.Add(visual);
      visual.PropertyChanged += OnAuditPropertyChanged;
      visual.ParentChanged += OnAuditParentChanged;
    }
    RecordControlAudit();
  }

  private void OnAuditPropertyChanged(object? sender, PropertyChangedEventArgs args)
  {
    if (args.PropertyName is nameof(IsVisible) or nameof(IsEnabled) or nameof(Switch.IsToggled))
      RecordControlAudit();
  }

  partial void RecordControlAudit()
  {
    if (CatalystGuiAudit.Current is not { } audit) return;
    var days = new JsonArray();
    foreach (var child in DaysControls.Children)
    {
      if (child is Button { FontAttributes: FontAttributes.Bold, CommandParameter: string day })
        days.Add(int.Parse(day, CultureInfo.InvariantCulture));
    }
    audit.RecordControls(new JsonObject
    {
      ["preferences"] = new JsonObject
      {
        ["is_engagement_emails_enabled"] = EngagementSwitch.IsToggled,
        ["news_digest_frequency"] = Value(NewsPicker),
        ["is_moderation_emails_enabled"] = ModerationSwitch.IsToggled,
        ["community_digest_frequency"] = Value(CommunityPicker),
        ["moderation_email_cadence"] = Value(CadencePicker),
        ["moderation_email_days_of_week"] = days,
        ["moderation_email_time_of_day"] = TimeEntry.Text,
        ["moderation_email_timezone"] = TimezonePicker.SelectedItem as string,
      },
      ["scheduleVisible"] = EffectivelyVisible(ScheduleControls),
      ["daysVisible"] = EffectivelyVisible(DaysControls),
      ["ready"] = EffectivelyVisible(this) && model is not null && acceptControlEvents &&
          !isSynchronizing && EngagementSwitch.IsEnabled && ModerationSwitch.IsEnabled,
    });
  }

  private static bool EffectivelyVisible(VisualElement control)
  {
    for (Element? element = control; element is not null; element = element.Parent)
      if (element is VisualElement visual && !visual.IsVisible) return false;
    return true;
  }
}
#endif
