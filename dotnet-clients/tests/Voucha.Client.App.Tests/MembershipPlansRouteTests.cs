using System.Net;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class MembershipPlansRouteTests
{
  [Fact]
  public async Task PublicLinkOpensARecoverableComparisonAndBackReturnsToTheOriginalPage()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var start = new ContentPage();
    var navigation = new NavigationPage(start);
    var app = new PlansApplication(navigation);
    app.Resources["native.swift.membership.plansLoadFailure"] = "Unable to load membership plans.";
    var window = ((IApplication)app).CreateWindow(null);
    window.Created();
    window.Activated();
    using var handler = new RecordingHandler([
      new RecordedResponse("{}", HttpStatusCode.BadRequest),
      new RecordedResponse(ApiFixtureLoader.LoadResponse("native.memberships.plans.default")),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    var resolution = NativeDeepLinkResolver.Resolve("voucha://plans", NavigationViewer.Anonymous);
    Assert.Null(MembershipPlansPage.TryOpenAsync(resolution with { IsVisible = false }, navigation.Navigation, () => client));
    Assert.Empty(handler.Requests);
    var route = MembershipPlansPage.TryOpenAsync(resolution, start.Navigation, () => client);
    Assert.NotNull(route);
    await route.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    var page = Assert.IsType<MembershipPlansPage>(navigation.CurrentPage);
    ((IPageController)page).SendAppearing();
    Assert.Contains(page.GetVisualTreeDescendants().OfType<Label>(), label => label.Text == "Unable to load membership plans.");
    Assert.Single(page.GetVisualTreeDescendants().OfType<Button>()).SendClicked();
    Assert.Contains(page.GetVisualTreeDescendants().OfType<Label>(), label => label.Text == "Contribution capacity: Most");
    await navigation.PopAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    Assert.Same(start, navigation.CurrentPage);
    Assert.Equal(2, handler.Requests.Count);
    Assert.All(handler.Requests, request =>
    {
      Assert.Equal(HttpMethod.Get, request.Method);
      Assert.Equal("/api/v1/memberships/plans", request.PathAndQuery);
    });
  }

  private sealed class PlansApplication(Page page) : Application
  {
    protected override Window CreateWindow(IActivationState? activationState) => new(page);
  }
}
