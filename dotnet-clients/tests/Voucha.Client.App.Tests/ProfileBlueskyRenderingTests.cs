using System.Reflection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.App.Support;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Images;
using Voucha.Client.Core.LandingPages;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Profiles;
using Voucha.Client.Core.Settings;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class ProfileBlueskyRenderingTests
{
  [Fact]
  public async Task PublicProfileShowsAndClearsTheHandleAcrossReloads()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    foreach (var styleKey in new[] { "Body", "Eyebrow", "Headline", "Metadata" })
      app.Resources[styleKey] = new Style(typeof(Label));
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(controller);
    app.Resources["UiLocalizedValue"] = new UiLocalizedValueConverter(localization);
    app.Resources["UiLocaleVersion"] = new UiLocaleVersion(controller);
    app.Resources["ProfilePlacementImageSource96"] = new PlacementImageSourceConverter(
        new AppConfig(new Uri("https://api.test"), ImageBaseUrl: new Uri("https://images.test")), 96);
    var heading = UiLocalization.English.Localize(UiMessageKey.NativeSwiftSettingsBluesky);
    app.Resources[UiMessageKey.NativeSwiftSettingsBluesky.Value] = heading;
    var settings = DispatchProxy.Create<ISettingsService, ProfilePrivateMetricRenderingTests.MetricSettingsProxy>();
    var proxy = (ProfilePrivateMetricRenderingTests.MetricSettingsProxy)settings;
    using var model = new ProfileViewModel(settings,
        DispatchProxy.Create<ILandingPagesService, ProfilePageLocalAvatarPreviewTests.UnusedService>(),
        DispatchProxy.Create<IPostsService, ProfilePageLocalAvatarPreviewTests.PostsProxy>(),
        DispatchProxy.Create<IImageUploadService, ProfilePageLocalAvatarPreviewTests.UnusedService>(),
        new AppConfig(new Uri("https://api.test")), localization, controller);
    var page = new ProfilePage(model);
    var token = TestContext.Current.CancellationToken;
    await model.LoadPublicAsync("alice", cancellationToken: token);
    Assert.Null(model.ErrorMessage);
    var title = Assert.Single(VisualTreeElements.Descendants<Label>(page), label => label.Text == heading);
    var section = Assert.IsType<VerticalStackLayout>(title.Parent);
    var handle = Assert.Single(section.Children.OfType<Label>(), label => label != title);
    Assert.False(section.IsVisible);
    Assert.True(string.IsNullOrEmpty(handle.Text));

    proxy.NextProfile = Task.FromResult(new UserResponse(new User("user-1", "alice"),
        BlueskyAccount: new BlueskyAccount("did:plc:fixture", "alice.example")));
    await model.LoadPublicAsync("alice", cancellationToken: token);
    Assert.Null(model.ErrorMessage);
    Assert.True(section.IsVisible);
    Assert.True(handle.IsVisible);
    Assert.Equal("@alice.example", handle.Text);

    await model.LoadPublicAsync("alice", cancellationToken: token);
    Assert.Null(model.ErrorMessage);
    Assert.False(section.IsVisible);
    Assert.True(string.IsNullOrEmpty(handle.Text));
  }
}
