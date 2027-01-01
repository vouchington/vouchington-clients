using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Apple = Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Settings;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class NotificationPreferencesViewTests
{
  [Fact]
  public void PrivacyWheelPublishesSelectionOnlyWhenFinished()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application
    {
      Resources =
      {
        ["Headline"] = new Style(typeof(Label)),
        ["Body"] = new Style(typeof(Label)),
        ["Metadata"] = new Style(typeof(Label)),
      },
    };
    using var settings = new SettingsViewModel(new SettingsService());
    var page = new SettingsPage(settings);
    var rows = page.GetVisualTreeDescendants().OfType<CollectionView>()
        .Single(view => ReferenceEquals(view.ItemsSource, settings.PrivacySelections));
    var row = Assert.IsType<Border>(rows.ItemTemplate.CreateContent());
    var picker = Assert.Single(row.GetVisualTreeDescendants().OfType<Picker>());

    Assert.Equal(Apple.UpdateMode.WhenFinished, Apple.Picker.GetUpdateMode(picker));
  }

  [Fact]
  public async Task TimeEntryRemainsEnabledAndCommitsOnlyTheFinalHour()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application { Resources = { ["Headline"] = new Style(typeof(Label)), ["Body"] = new Style(typeof(Label)) } };
    using var model = new NotificationPreferencesViewModel(new SettingsService());
    var view = new NotificationPreferencesView { BindingContext = model };
    await model.LoadAsync(TestContext.Current.CancellationToken);
    view.SynchronizeControls();
    var changes = new List<NotificationPreferenceChangedEventArgs>();
    view.PreferenceChanged += (_, change) => changes.Add(change);
    var editor = Find<Entry>(view, "notification-time");
    var save = Find<Button>(view, "notification-time-save");
    editor.Text = "1";
    Assert.False(save.IsEnabled);
    Assert.Empty(changes);
    Assert.True(editor.IsEnabled);
    editor.Text = "10";
    Assert.True(editor.IsEnabled);
    Assert.Empty(changes);
    editor.Text = "10:00";
    Assert.Empty(changes);
    Assert.True(save.IsVisible);
    Assert.True(save.IsEnabled);
    save.SendClicked();

    var change = Assert.Single(changes);
    Assert.Equal("time", change.Field);
    Assert.Equal(TimeSpan.FromHours(10), change.Value);
  }

  [Fact]
  public async Task SavingNewsDigestDoesNotRestoreTheOldPickerSelectionDuringEnablementRefresh()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application { Resources = { ["Headline"] = new Style(typeof(Label)), ["Body"] = new Style(typeof(Label)) } };
    var service = new SettingsService();
    using var model = new NotificationPreferencesViewModel(service);
    var view = new NotificationPreferencesView { BindingContext = model };
    await model.LoadAsync(TestContext.Current.CancellationToken);
    view.SynchronizeControls();
    var news = Find<Picker>(view, "notification-news-digest");
    Assert.Equal("weekly", model.NewsDigestFrequency);
    news.SelectedItem = model.DigestOptions.Single(option => option.Value == "daily");
    var selections = new List<object?>();
    news.SelectedIndexChanged += (_, _) => selections.Add(news.SelectedItem);
    service.Preferences = service.Preferences with { NewsDigestFrequency = "daily" };

    await model.SetNewsDigestAsync("daily", TestContext.Current.CancellationToken);

    Assert.Empty(selections);
    Assert.Equal("daily", Assert.IsType<SettingsOptionViewModel>(news.SelectedItem).Value);
  }

  [Fact]
  public async Task WeekdayConflictOffersRetryAfterFailedRefreshAndRestoresFreshControls()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application
    {
      Resources =
      {
        ["Headline"] = new Style(typeof(Label)),
        ["Body"] = new Style(typeof(Label)),
        ["Metadata"] = new Style(typeof(Label)),
        ["native.dotnet.csharp.actionFailed"] = "Action failed",
      },
    };
    var service = new SettingsService();
    using var settings = new SettingsViewModel(service);
    using var preferences = new NotificationPreferencesViewModel(service, new NoTimezoneResolver());
    var page = new SettingsPage(settings);
    var match = NativeDeepLinkResolver.Resolve("/my/notification-settings", new NavigationViewer(true, [])).Match;
    await page.ApplyAppearingNotificationRouteForTestAsync(Assert.IsType<NativeRouteMatch>(match), preferences);
    var refresh = Find<Button>(page, "notification-refresh-days");
    var warning = Assert.IsType<VerticalStackLayout>(refresh.Parent);
    Assert.False(warning.IsVisible);
    service.PendingUpdate = new TaskCompletionSource<EmailPreferencesResponse>();
    service.PendingUpdate.SetException(new VouchaApiException(System.Net.HttpStatusCode.Conflict, "{}"));
    var friday = Find<Button>(page, "notification-day-5");
    ((IButtonController)friday).SendClicked();
    Assert.True(warning.IsVisible);
    Assert.False(friday.IsEnabled);
    var error = Find<Label>(page, "notification-refresh-days-error");
    Assert.False(error.IsVisible);
    var original = service.LastUpdate;
    service.LoadError = new HttpRequestException("private");
    ((IButtonController)refresh).SendClicked();
    Assert.True(error.IsVisible);
    Assert.Equal("Action failed", error.Text);
    Assert.True(warning.IsVisible);
    Assert.False(friday.IsEnabled);
    Assert.True(refresh.IsEnabled);
    Assert.Same(original, service.LastUpdate);
    service.LoadError = null;
    service.PendingUpdate = null;
    service.Preferences = service.Preferences with { ModerationEmailDaysOfWeek = [3] };
    ((IButtonController)refresh).SendClicked();
    Assert.False(warning.IsVisible);
    Assert.True(friday.IsEnabled);
    Assert.Equal([3], preferences.ModerationEmailDaysOfWeek);
    Assert.False(error.IsVisible);
    ((IButtonController)friday).SendClicked();
    Assert.Equal([3], service.LastUpdate?.ExpectedModerationEmailDaysOfWeek);
    Assert.Equal([3, 5], service.LastUpdate?.ModerationEmailDaysOfWeek);
  }

  [Fact]
  public async Task ColdNotificationRouteLoadsPreferencesBeforeTheScrollHandlerAttaches()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application
    {
      Resources =
      {
        ["Headline"] = new Style(typeof(Label)),
        ["Body"] = new Style(typeof(Label)),
        ["Metadata"] = new Style(typeof(Label)),
      },
    };
    var service = new SettingsService();
    using var settings = new SettingsViewModel(service);
    using var preferences = new NotificationPreferencesViewModel(service);
    var page = new SettingsPage(settings);
    Assert.Null(page.FindByName<ScrollView>("SettingsScroll").Handler);
    var match = NativeDeepLinkResolver.Resolve("/my/notification-settings", new NavigationViewer(true, [])).Match;

    await page.ApplyAppearingNotificationRouteForTestAsync(Assert.IsType<NativeRouteMatch>(match), preferences)
        .WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

    Assert.True(page.NotificationSectionVisibleForTest);
    Assert.True(Find<Switch>(page, "notification-engagement").IsToggled);
    Assert.True(Find<Switch>(page, "notification-moderation").IsToggled);
  }

  [Fact]
  public async Task RenderedModerationScheduleAppearsAndDisappearsAfterPreferenceMutations()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application { Resources = { ["Headline"] = new Style(typeof(Label)), ["Body"] = new Style(typeof(Label)) } };
    var service = new SettingsService();
    var model = new NotificationPreferencesViewModel(service);
    var view = new NotificationPreferencesView { BindingContext = model };
    await model.LoadAsync(TestContext.Current.CancellationToken);
    view.SynchronizeControls();

    var schedule = Assert.IsType<VerticalStackLayout>(Find<Picker>(view, "notification-cadence").Parent);
    var days = view.FindByName<HorizontalStackLayout>("DaysControls");
    Assert.True(schedule.IsVisible);
    Assert.True(days.IsVisible);

    service.Preferences = service.Preferences with { ModerationEmailsEnabled = false };
    await model.SetModerationEmailsAsync(false, TestContext.Current.CancellationToken);
    Assert.False(schedule.IsVisible);
    Assert.False(days.IsVisible);

    service.Preferences = service.Preferences with { ModerationEmailsEnabled = true };
    await model.SetModerationEmailsAsync(true, TestContext.Current.CancellationToken);
    Assert.True(schedule.IsVisible);
    Assert.True(days.IsVisible);
  }
}
