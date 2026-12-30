using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class ModerationClassifierPageTests
{
  [Fact]
  public async Task EmptyStateOnlyAppearsAfterTheFinalSuccessfulClassifierPage()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    Application.Current ??= new Application();
    using var handler = new RecordingHandler([
      new RecordedResponse("""{"results":[],"page_info":{"has_next_page":true,"end_cursor":"next"}}"""),
      new RecordedResponse("""{"results":[],"page_info":{"has_next_page":false}}"""),
      new RecordedResponse("""{"results":[],"page_info":{"has_next_page":false}}"""),
      new RecordedResponse("{}", System.Net.HttpStatusCode.ServiceUnavailable),
      new RecordedResponse(ApiFixtureLoader.LoadResponse("engineering.admin.classifiers.list")),
    ]);
    using var gate = new RefreshGate(handler);
    using var http = new HttpClient(gate) { BaseAddress = new Uri("https://api.test") };
    using var model = new ModerationAppealsViewModel(new ModerationModalAppealsService(),
        new NavigationViewer(true, ["moderator"]), classifierService: new ApiModerationService(new VouchaApiClient(http)));
    var list = Assert.IsType<ModerationViewModel>(model.Classifiers);
    var page = new ModerationPage(list);
    var key = UiMessageKey.NativeSwiftRouteSurfaceNoResults;
    page.Resources[key.Value] = UiLocalization.English.Localize(key);
    var empty = Assert.Single(VisualTreeElements.Descendants<Label>(page), label => label.Text == "No results");
    var token = TestContext.Current.CancellationToken;
    Assert.False(empty.IsVisible);
    await list.LoadAsync(token);
    Assert.True(list.HasMore);
    Assert.False(empty.IsVisible);
    await list.LoadMoreAsync(token);
    Assert.True(empty.IsVisible);

    gate.HoldNext = true;
    var refresh = list.LoadAsync(token);
    try
    {
      await gate.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
      Assert.True(list.IsLoading);
      Assert.False(empty.IsVisible);
    }
    finally
    {
      gate.Release.TrySetResult();
      await refresh;
    }

    Assert.False(list.IsLoading);
    Assert.True(empty.IsVisible);
    await list.LoadAsync(token);
    Assert.True(list.HasError);
    Assert.False(empty.IsVisible);
    await list.LoadAsync(token);
    Assert.Single(list.Items);
    Assert.False(empty.IsVisible);
  }

  private sealed class RefreshGate(HttpMessageHandler inner) : DelegatingHandler(inner)
  {
    public bool HoldNext { get; set; }
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (HoldNext)
      {
        HoldNext = false;
        Started.TrySetResult();
        await Release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
      }
      return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
  }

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
