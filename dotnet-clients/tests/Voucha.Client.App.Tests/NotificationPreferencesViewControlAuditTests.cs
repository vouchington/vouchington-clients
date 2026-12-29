#if DEBUG
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Settings;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class NotificationPreferencesViewTests
{
  [Fact]
  public async Task AppliedControlAuditWaitsForEventReleaseAndTracksActualVisibilityAndEnabledState()
  {
    var dispatcher = new AuditDispatcher();
    DispatcherProvider.SetCurrent(dispatcher);
    _ = new Application { Resources = { ["Headline"] = new Style(typeof(Label)), ["Body"] = new Style(typeof(Label)) } };
    var directory = Path.Combine(Path.GetTempPath(), "voucha-controls-" + Guid.NewGuid());
    Directory.CreateDirectory(directory);
    var result = Path.Combine(directory, "result.json");
    var previous = Environment.GetEnvironmentVariable("CATALYST_GUI_RESULT");
    JsonNode Controls() => JsonNode.Parse(File.ReadAllText(result + ".app.json"))!["controls"]!;
    try
    {
      Environment.SetEnvironmentVariable("CATALYST_GUI_RESULT", result);
      CatalystGuiAudit.Start(new JsonObject());
      var service = new SettingsService();
      service.Preferences = service.Preferences with { ModerationEmailTimezone = "America/Los_Angeles" };
      using var model = new NotificationPreferencesViewModel(service);
      var view = new NotificationPreferencesView { BindingContext = model };
      var parent = new VerticalStackLayout { Children = { view } };
      await model.LoadAsync(TestContext.Current.CancellationToken);
      view.SynchronizeControls();
      Assert.False(Controls()["ready"]!.GetValue<bool>());
      dispatcher.Release();
      Assert.True(Controls()["ready"]!.GetValue<bool>());
      Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""
          {
            "is_engagement_emails_enabled": true,
            "news_digest_frequency": "weekly",
            "is_moderation_emails_enabled": true,
            "community_digest_frequency": "weekly",
            "moderation_email_cadence": "selected_days",
            "moderation_email_days_of_week": [1],
            "moderation_email_time_of_day": "09:00",
            "moderation_email_timezone": "America/Los_Angeles"
          }
          """), Controls()["preferences"]));
      Assert.True(Controls()["scheduleVisible"]!.GetValue<bool>());
      Assert.True(Controls()["daysVisible"]!.GetValue<bool>());

      service.Preferences = service.Preferences with { ModerationEmailsEnabled = false };
      await model.SetModerationEmailsAsync(false, TestContext.Current.CancellationToken);
      dispatcher.Release();
      Assert.False(Controls()["preferences"]!["is_moderation_emails_enabled"]!.GetValue<bool>());
      Assert.False(Controls()["scheduleVisible"]!.GetValue<bool>());
      Assert.False(Controls()["daysVisible"]!.GetValue<bool>());
      Assert.Equal("09:00", Controls()["preferences"]!["moderation_email_time_of_day"]!.GetValue<string>());

      // The audit must follow actual controls even when their state differs from the model.
      view.FindByName<VerticalStackLayout>("ScheduleControls").IsVisible = true;
      Assert.True(Controls()["scheduleVisible"]!.GetValue<bool>());
      var engagement = Find<Switch>(view, "notification-engagement");
      engagement.IsEnabled = false;
      Assert.False(Controls()["ready"]!.GetValue<bool>());
      engagement.IsEnabled = true;
      Assert.True(Controls()["ready"]!.GetValue<bool>());
      parent.IsVisible = false;
      Assert.False(Controls()["ready"]!.GetValue<bool>());
      Assert.False(Controls()["scheduleVisible"]!.GetValue<bool>());
      parent.IsVisible = true;
      Assert.True(Controls()["ready"]!.GetValue<bool>());
    }
    finally
    {
      Environment.SetEnvironmentVariable("CATALYST_GUI_RESULT", null);
      CatalystGuiAudit.Start(new JsonObject());
      Environment.SetEnvironmentVariable("CATALYST_GUI_RESULT", previous);
      Directory.Delete(directory, true);
      DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    }
  }

  [Fact]
  public async Task PickerAuditRecordsTheCommittedSelectionAndTheSheetClosing()
  {
    DispatcherProvider.SetCurrent(new AuditDispatcher());
    _ = new Application { Resources = { ["Headline"] = new Style(typeof(Label)), ["Body"] = new Style(typeof(Label)) } };
    var directory = Path.Combine(Path.GetTempPath(), "voucha-picker-audit-" + Guid.NewGuid());
    Directory.CreateDirectory(directory);
    var result = Path.Combine(directory, "result.json");
    var previous = Environment.GetEnvironmentVariable("CATALYST_GUI_RESULT");
    JsonArray Events() => JsonNode.Parse(File.ReadAllText(result + ".app.json"))!["pickerEvents"]!.AsArray();
    try
    {
      Environment.SetEnvironmentVariable("CATALYST_GUI_RESULT", result);
      CatalystGuiAudit.Start(new JsonObject());
      var service = new SettingsService();
      service.Preferences = service.Preferences with { ModerationEmailTimezone = "America/Los_Angeles" };
      using var model = new NotificationPreferencesViewModel(service);
      var view = new NotificationPreferencesView { BindingContext = model };
      await model.LoadAsync(TestContext.Current.CancellationToken);
      view.SynchronizeControls();
      var timezone = Find<Picker>(view, "notification-timezone");
      var start = Events().Count;

      // The portable renderer has no UIKit wheel. It must never substitute the MAUI index.
      JsonObject Wheel(string kind) => new() { ["field"] = "moderation_email_timezone", ["kind"] = kind, ["value"] = null };
      ((IView)timezone).IsFocused = true;
      timezone.ItemsSource = timezone.ItemsSource.Cast<string>().ToList();
      ((IView)timezone).IsFocused = false;
      var other = timezone.ItemsSource.Cast<string>().First(value => value != "America/Los_Angeles");
      ((IView)timezone).IsFocused = true;
      timezone.SelectedItem = other;
      ((IView)timezone).IsFocused = false;

      Assert.True(JsonNode.DeepEquals(new JsonArray(
          Wheel("wheel-focused"),
          Wheel("wheel-before-rebind"),
          Wheel("wheel-unfocused"),
          new JsonObject { ["field"] = "moderation_email_timezone", ["kind"] = "closed", ["value"] = "America/Los_Angeles" },
          Wheel("wheel-focused"),
          new JsonObject { ["field"] = "moderation_email_timezone", ["kind"] = "selected", ["value"] = other },
          Wheel("wheel-unfocused"),
          new JsonObject { ["field"] = "moderation_email_timezone", ["kind"] = "closed", ["value"] = other }),
          new JsonArray(Events().Skip(start).Select(item => item!.DeepClone()).ToArray())));
    }
    finally
    {
      Environment.SetEnvironmentVariable("CATALYST_GUI_RESULT", null);
      CatalystGuiAudit.Start(new JsonObject());
      Environment.SetEnvironmentVariable("CATALYST_GUI_RESULT", previous);
      Directory.Delete(directory, true);
      DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    }
  }

  private sealed class AuditDispatcher : IDispatcher, IDispatcherProvider
  {
    private readonly Queue<Action> pending = new();
    public bool IsDispatchRequired => false;
    public IDispatcher GetForCurrentThread() => this;
    public bool Dispatch(Action action) { action(); return true; }
    public bool DispatchDelayed(TimeSpan delay, Action action) { pending.Enqueue(action); return true; }
    public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
    public void Release() { while (pending.TryDequeue(out var action)) action(); }
  }
}
#endif
