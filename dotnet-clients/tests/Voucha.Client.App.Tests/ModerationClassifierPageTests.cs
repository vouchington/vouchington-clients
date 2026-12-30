using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class ModerationClassifierPageTests
{
  [Theory]
  [InlineData("administrator")]
  [InlineData("moderator")]
  public async Task StaffCanOpenClassifierListAndReadActiveModel(string role)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    Application.Current ??= new Application();
    using var handler = new RecordingHandler(ApiFixtureLoader.LoadResponse("engineering.admin.classifiers.list"));
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var provider = new MutableNavigationViewerProvider();
    provider.SetViewer(new NavigationViewer(true, [role], IdentityId: "first"));
    using var model = new ModerationAppealsViewModel(new ModerationModalAppealsService(), provider.CurrentViewer,
        viewerProvider: provider, classifierService: new ApiModerationService(new VouchaApiClient(http)));
    using var appeals = new ModerationAppealsPage(model);
    var navigation = new NavigationPage(appeals);
    var button = Assert.Single(VisualTreeElements.Descendants<Button>(appeals), b => b.AutomationId == "staff-classifiers");
    button.SendClicked();
    var page = Assert.IsType<ModerationPage>(navigation.Navigation.NavigationStack.Last());
    await model.Classifiers!.LoadAsync(TestContext.Current.CancellationToken);
    var list = Assert.Single(VisualTreeElements.Descendants<CollectionView>(page));
    var row = Assert.Single(list.ItemsSource.Cast<ModerationRow>());
    var content = Assert.IsType<VerticalStackLayout>(list.ItemTemplate.CreateContent());
    content.BindingContext = row;
    Assert.Equal(["post-topic", "fixture-model"], content.Children.OfType<Label>().Select(label => label.Text));
    provider.SetViewer(new NavigationViewer(true, [role], IdentityId: "second"));
    Assert.Empty(list.ItemsSource);
    Assert.False(button.IsVisible);
  }
}
