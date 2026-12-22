using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class CommunityRestrictionStatusPageTests
{
  [Fact]
  public async Task PastTabShowsItsEmptyTextAndOffersNoLift()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(
        new HttpClient(new EmptyRestrictionsHandler()) { BaseAddress = new Uri("https://api.test") })));
    var page = new CommunityRestrictionsPage(
        model, new AnonymousSessionStore(), new AppConfig(new Uri("https://api.test")));
    await model.LoadSurfaceAsync(
        "test-community", CommunityDetailSurfaceSection.Restrictions, TestContext.Current.CancellationToken);

    Assert.False(Field<Label>(page, "noPastRestrictionsLabel").IsVisible);
    Assert.True(Field<Button>(page, "liftRestrictionButton").IsVisible);

    await model.SelectRestrictionStatusAsync(
        CommunityRestrictionStatus.Past, TestContext.Current.CancellationToken);

    Assert.True(Field<Label>(page, "noPastRestrictionsLabel").IsVisible);
    Assert.False(Field<Button>(page, "liftRestrictionButton").IsVisible);
    Assert.False(Field<Button>(page, "pastRestrictionsButton").IsEnabled);
    Assert.True(Field<Button>(page, "activeRestrictionsButton").IsEnabled);
  }

  private static T Field<T>(CommunitySectionPage page, string name) =>
      Assert.IsType<T>(typeof(CommunitySectionPage)
          .GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
          .GetValue(page));

  private static string Fixture(string id)
  {
    var manifest = JsonNode.Parse(File.ReadAllText(ContractPaths.ApiFixture("manifest.json")))!;
    var path = manifest["fixtures"]!.AsArray().Single(entry => (string?)entry?["id"] == id)!["bodyFile"]!.GetValue<string>();
    return File.ReadAllText(ContractPaths.ApiFixture(path));
  }

  private sealed class EmptyRestrictionsHandler : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var fixture = request.RequestUri!.AbsolutePath switch
      {
        "/api/v1/communities/test-community" => "web.communities.show.default",
        "/api/v1/communities/test-community/members" => "web.communities.members.default",
        "/api/v1/communities/test-community/posts" => "web.communities.posts.default",
        "/api/v1/communities/test-community/list-items/counts" => "web.communities.list-items.counts.default",
        "/api/v1/communities/test-community/restrictions" => "web.communities.restrictions.default",
        _ => null,
      };
      return Task.FromResult(new HttpResponseMessage(fixture is null ? HttpStatusCode.NotFound : HttpStatusCode.OK)
      {
        Content = new StringContent(fixture is null ? "{}" : Fixture(fixture), Encoding.UTF8, "application/json"),
        RequestMessage = request,
      });
    }
  }
}
