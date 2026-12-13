using Microsoft.Maui.Controls;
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
