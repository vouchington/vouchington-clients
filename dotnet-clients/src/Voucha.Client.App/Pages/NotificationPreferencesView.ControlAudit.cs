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
        ["moderation_email_time_of_day"] = TimeControl.Time?.ToString(@"hh\:mm", CultureInfo.InvariantCulture),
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
