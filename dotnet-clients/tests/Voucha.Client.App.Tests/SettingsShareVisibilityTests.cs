using System.Net;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Settings;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class NotificationPreferencesViewTests
{
  [Fact]
  public async Task SharesPickerShowsTheSavedAudienceAndLocksOnlyDuringItsPatch()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    foreach (var name in new[] { "Headline", "Body", "Metadata" }) Application.Current!.Resources[name] = new Style(typeof(Label));
    using var handler = new RecordingHandler("""{"identity":{"id":"user-1","username":"alice","shares_visibility":"followers"}}""");
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var jar = new SessionCookieJar(new CookieContainer(), http.BaseAddress, new NoStoredCookies());
    ISessionStore store = new CookieSessionStore(new VouchaApiClient(http), jar);
    var token = TestContext.Current.CancellationToken;
    await store.RefreshAsync(token);
    var service = new SettingsService { PendingShares = new(TaskCreationOptions.RunContinuationsAsynchronously) };
    using var settings = new SettingsViewModel(service, sessionStore: store);
    var page = new SettingsPage(settings, store);
    await settings.LoadAsync(token);
    var collection = page.GetVisualTreeDescendants().OfType<CollectionView>()
        .Single(view => ReferenceEquals(view.ItemsSource, settings.PrivacySelections));
    var row = Assert.IsType<Border>(collection.ItemTemplate.CreateContent());
    var option = Assert.Single(settings.PrivacySelections, item => item.Key == "shares_visibility");
    row.BindingContext = option;
    var picker = Assert.Single(row.GetVisualTreeDescendants().OfType<Picker>());
    Assert.Equal("followers", Assert.IsType<SettingsOptionViewModel>(picker.SelectedItem).Value);
    picker.SelectedItem = option.Options.Single(item => item.Value == "users");
    var pending = settings.UpdatePrivacySelectionAsync(option, token);
    Assert.False(picker.IsEnabled);
    service.PendingShares.SetResult(new UserResponse(new User("user-1", "alice", SharesVisibility: "users")));
    await pending;
    Assert.True(picker.IsEnabled);
    Assert.Equal("users", store.Current.Identity?.SharesVisibility);
  }

  private sealed class NoStoredCookies : ISessionCookiePersistence
  {
    public Task<string?> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
    public Task WriteAsync(string serializedCookies, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ClearAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
