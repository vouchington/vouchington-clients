using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class CommunityBanPickerLocaleTests
{
  [Fact]
  public async Task DeletedUserLabelFollowsALocaleChangeAndKeepsTheSelection()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    UiCopy.UseLocalization(UiLocalization.English);
    _ = new Application();
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var model = new CommunityDetailViewModel(
        new ApiCommunitiesService(new VouchaApiClient(
            new HttpClient(new BansHandler()) { BaseAddress = new Uri("https://api.test") })),
        localization: new UiLocalization(controller),
        localeController: controller);
    var page = new CommunityBansPage(model, new AnonymousSessionStore(), new AppConfig(new Uri("https://api.test")));
    await model.LoadSurfaceAsync(
        "test-community", CommunityDetailSurfaceSection.Bans, TestContext.Current.CancellationToken);
    var picker = Assert.Single(VisualTreeElements.Descendants<Picker>(page),
        element => element.ItemDisplayBinding is Binding { Path: nameof(CommunityBanRow.PickerLabel) });
    var selected = model.BanRows[0];
    picker.SelectedItem = selected;
    Assert.StartsWith("Deleted user · ", picker.Items[0], StringComparison.Ordinal);

    controller.ApplySavedLocale("es");

    Assert.StartsWith("Usuario eliminado · ", picker.Items[0], StringComparison.Ordinal);
    Assert.Same(selected, picker.SelectedItem);
  }

  private static string Fixture(string id)
  {
    var manifest = JsonNode.Parse(File.ReadAllText(ContractPaths.ApiFixture("manifest.json")))!;
    var path = manifest["fixtures"]!.AsArray().Single(entry => (string?)entry?["id"] == id)!["bodyFile"]!.GetValue<string>();
    return File.ReadAllText(ContractPaths.ApiFixture(path));
  }

  private sealed class BansHandler : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var body = request.RequestUri!.AbsolutePath switch
      {
        "/api/v1/communities/test-community" => Fixture("web.communities.show.default"),
        "/api/v1/communities/test-community/members" => Fixture("web.communities.members.default"),
        "/api/v1/communities/test-community/posts" => Fixture("web.communities.posts.default"),
        "/api/v1/communities/test-community/list-items/counts" => Fixture("web.communities.list-items.counts.default"),
        "/api/v1/communities/test-community/bans" => BansWithoutUsers(),
        _ => null,
      };
      return Task.FromResult(new HttpResponseMessage(body is null ? HttpStatusCode.NotFound : HttpStatusCode.OK)
      {
        Content = new StringContent(body ?? "{}", Encoding.UTF8, "application/json"),
        RequestMessage = request,
      });
    }

    // Every banned account is missing from `users`, so each row is a deleted user.
    private static string BansWithoutUsers()
    {
      var page = JsonNode.Parse(Fixture("native.communities.bans.active.default"))!;
      page["users"] = new JsonObject();
      return page.ToJsonString();
    }
  }
}
