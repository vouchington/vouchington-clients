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
}
