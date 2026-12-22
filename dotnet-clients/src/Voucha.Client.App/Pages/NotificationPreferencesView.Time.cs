using System.Globalization;

namespace Voucha.Client.App.Pages;

public sealed partial class NotificationPreferencesView
{
  private void InitializeTimeEditor()
  {
#if WINDOWS
    TimeControl.AutomationId = "notification-time";
    TimeControl.PropertyChanged += (_, e) =>
    {
      if (e.PropertyName == nameof(TimePicker.Time) && TimeControl.Time is { } time)
        CommitTime(time);
    };
#else
    // Catalyst's inline picker can reset its hour segment after the first digit.
    // Keep the draft as text until the user submits a complete 24-hour time.
    TimeControl.IsVisible = false;
    TimeEntry.AutomationId = "notification-time";
    TimeEditor.IsVisible = true;
    TimeEntry.TextChanged += (_, _) => SaveTime.IsEnabled = TryReadTime(out _);
    SaveTime.Clicked += (_, _) =>
    {
      if (TimeEntry.IsEnabled && TryReadTime(out var time)) CommitTime(time);
    };
#endif
  }

  private bool TryReadTime(out TimeSpan time) =>
      TimeSpan.TryParseExact(TimeEntry.Text, @"hh\:mm", CultureInfo.InvariantCulture, out time);

  private void SynchronizeTime(string value)
  {
#if WINDOWS
    TimeControl.Time = TimeSpan.Parse(value, CultureInfo.InvariantCulture);
#else
    TimeEntry.Text = value;
#endif
  }

  private void CommitTime(TimeSpan time)
  {
    if (time.ToString(@"hh\:mm", CultureInfo.InvariantCulture) != model?.ModerationEmailTimeOfDay)
      Raise("time", time);
  }
}
