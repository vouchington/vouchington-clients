using System.Net;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Tags;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class TagManagementPlansTests
{
  [Fact]
  public async Task ReachedTagLimitOffersRetryAndOpensTheMembershipComparisonWithoutAddingAnotherTag()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new Application();
    app.Resources["native.swift.membership.plansLoadFailure"] = "Unable to load membership plans.";
    using var handler = new RecordingHandler([
      new RecordedResponse("""{"code":"TAG_LIMIT_REACHED","message":"Tag limit reached"}""", HttpStatusCode.Forbidden),
      new RecordedResponse("{}", HttpStatusCode.BadRequest),
      new RecordedResponse(ApiFixtureLoader.LoadResponse("native.memberships.plans.default")),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    using var model = new TagManagementViewModel(client);
    model.SetContext(new TagManagementRouteContext("post", "post-1", "topic"));
    var page = new TagManagementPage(model, new AnonymousSessionStore(), client);
    var navigation = new NavigationPage(page);
    var button = Assert.Single(page.GetVisualTreeDescendants().OfType<Button>(),
        value => value.AutomationId == "tag-limit-cta-view-plans");
    Assert.False(button.IsVisible);

    await model.AddTagAsync("topic-2", TestContext.Current.CancellationToken);
    Assert.True(button.IsVisible);
    button.SendClicked();
    Assert.Same(page, navigation.CurrentPage);
    var failure = Assert.Single(page.GetVisualTreeDescendants().OfType<Label>(),
        label => label.Text == "Unable to load membership plans.");
    Assert.True(failure.IsVisible);
    Assert.True(button.IsEnabled);

    button.SendClicked();
    Assert.False(failure.IsVisible);
    var comparison = Assert.IsType<MembershipPlansPage>(navigation.CurrentPage);
    Assert.Contains(comparison.GetVisualTreeDescendants().OfType<Label>(),
        label => label.Text == "Contribution capacity: Most");
    await navigation.PopAsync();
    Assert.Same(page, navigation.CurrentPage);
    Assert.Equal("post-1", model.Context?.EntityIdOrSlug);
    Assert.Equal(3, handler.Requests.Count);
    Assert.All(handler.Requests.Skip(1), request =>
    {
      Assert.Equal(HttpMethod.Get, request.Method);
      Assert.Equal("/api/v1/memberships/plans", request.PathAndQuery);
    });
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  public async Task HeldCatalogIgnoresAnotherClickAndRequiresTheSameVisibleOffer(bool leave, bool withdraw)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var app = new TestApplication();
    app.Resources["native.swift.membership.plansLoadFailure"] = "Unable to load membership plans.";
    using var handler = new DeferredCatalog();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    using var model = new TagManagementViewModel(client);
    var page = new TagManagementPage(model, new AnonymousSessionStore(), client);
    var navigation = new NavigationPage(page);
    app.Root = navigation;
    var window = ((IApplication)app).CreateWindow(null);
    ((IWindow)window).Created();
    ((IWindow)window).Activated();
    var disappeared = false;
    page.Disappearing += (_, _) => disappeared = true;
    ((IPageController)page).SendAppearing();
    model.SetContext(new TagManagementRouteContext("post", "post-1", "topic"));
    var token = TestContext.Current.CancellationToken;
    await model.AddTagAsync("topic-2", token);
    var button = Assert.Single(page.GetVisualTreeDescendants().OfType<Button>(),
        value => value.AutomationId == "tag-limit-cta-view-plans");
    var failure = Assert.Single(page.GetVisualTreeDescendants().OfType<Label>(),
        label => label.Text == "Unable to load membership plans.");
    Assert.True(button.IsVisible);
    var clicked = ClickCompletion.Begin(button);
    Assert.False(button.IsEnabled);
    button.SendClicked();
    Assert.Equal(1, handler.Requests);
    if (leave) ((IPageController)page).SendDisappearing();
    Assert.Equal(leave, disappeared);
    if (withdraw)
    {
      await model.LoadAsync(token);
      Assert.False(button.IsVisible);
    }
    handler.Release.SetResult();
    await clicked.WaitAsync(TimeSpan.FromSeconds(10), token);
    Assert.Equal(1, handler.Requests);
    Assert.False(failure.IsVisible);
    Assert.True(button.IsEnabled);
    if (leave || withdraw) Assert.Same(page, navigation.CurrentPage);
    else Assert.IsType<MembershipPlansPage>(navigation.CurrentPage);
  }

  private sealed class TestApplication : Application
  {
    public Page? Root { get; set; }
    protected override Window CreateWindow(IActivationState? activationState) => new(Root!);
  }

  private sealed class DeferredCatalog : HttpMessageHandler
  {
    public int Requests { get; private set; }
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Post)
        return new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
          Content = new StringContent("""{"code":"TAG_LIMIT_REACHED","message":"Tag limit reached"}"""),
        };
      if (request.RequestUri?.AbsolutePath != "/api/v1/memberships/plans") return new HttpResponseMessage(HttpStatusCode.BadRequest);
      Requests++;
      // Deliver the late response even when the page has cancelled its request.
      await Release.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
      return new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent(ApiFixtureLoader.LoadResponse("native.memberships.plans.default")),
      };
    }
  }

  // Observe the completion of the real async void click handler, even when it correctly leaves the UI unchanged.
  private sealed class ClickCompletion : SynchronizationContext
  {
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static Task Begin(Button button)
    {
      var previous = Current;
      var click = new ClickCompletion();
      SetSynchronizationContext(click);
      try { button.SendClicked(); }
      finally { SetSynchronizationContext(previous); }
      return click.completion.Task;
    }

    public override void OperationCompleted() => completion.TrySetResult();
  }
}
