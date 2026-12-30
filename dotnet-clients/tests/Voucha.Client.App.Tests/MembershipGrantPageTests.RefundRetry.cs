using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.MembershipAdministration;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class MembershipGrantPageTests
{
  [Fact]
  public async Task FailedReloadAfterClosureKeepsTheOtherStoppedRefundActionable()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(controller);
    var model = new MembershipGrantViewModel(new Service(), localization);
    var data = JsonNode.Parse(ApiFixtureLoader.LoadResponse("web.memberships.refundable-charges.unavailable"))!;
    var operations = data["operations"]!.AsArray();
    var first = operations[0]!;
    var second = first.DeepClone();
    second["id"] = "019fafb8-a44c-73e2-890a-497ff3dd27aa";
    operations.Add(second);
    using var handler = new RecordingHandler([
        new(data.ToJsonString()), new("", HttpStatusCode.NoContent), new("{}", HttpStatusCode.BadGateway),
        new(data.ToJsonString()), new("{}", HttpStatusCode.Forbidden), new("""{"charges":[],"operations":[]}""")]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var page = new MembershipGrantPage(model, localization, controller, new VouchaApiClient(http), new RefundSession());
    var panel = Assert.Single(Descendants<MembershipRefundPanel>(page));
    Assert.Single(Descendants<Button>(page), button => button.AutomationId == "stripe-reviews");
    IEnumerable<Button> Buttons(string id) => Descendants<Button>(panel).Where(button => button.AutomationId == id);
    panel.Start();
    model.SelectUser(new UserSearchResult("019fafb8-a44c-73e2-890a-497ff3dd27a6", "alice"));
    await PageTestWait.WaitUntilAsync(() => Buttons("refund-review").Count() == 2);
    Descendants<Picker>(panel).First().SelectedIndex = 0;
    Buttons("refund-review").First().SendClicked();
    Assert.Single(Buttons("refund-confirm")).SendClicked();
    await PageTestWait.WaitUntilAsync(() => Buttons("refund-review").Count() == 1);
    var labels = Descendants<Label>(panel).Select(label => label.Text).ToArray();
    Assert.DoesNotContain(first["id"]!.GetValue<string>(), labels);
    Assert.Contains(second["id"]!.GetValue<string>(), labels);
    Assert.Contains(localization.Localize(UiMessageKey.SharedMembershipRefundDrop), labels);
    Assert.Contains(localization.Localize(UiMessageKey.ExtractedAdminMembershipRefundPanelChargesUnavailable), labels);
    Assert.Single(Descendants<Picker>(panel)).SelectedIndex = 1;
    Assert.Single(Buttons("refund-review")).SendClicked();
    Assert.True(Assert.Single(Buttons("refund-confirm")).IsEnabled);
    Assert.Single(Buttons("refund-cancel")).SendClicked();
    Assert.Single(Buttons("refund-refresh")).SendClicked();
    await PageTestWait.WaitUntilAsync(() => Buttons("refund-refresh").Any());
    Assert.Single(Buttons("refund-review"));
    Assert.DoesNotContain(Descendants<Label>(panel), label => label.Text == first["id"]!.GetValue<string>());
    Assert.Single(Buttons("refund-refresh")).SendClicked();
    await PageTestWait.WaitUntilAsync(() => Buttons("refund-refresh").Any());
    Assert.Empty(Buttons("refund-review"));
    Assert.Empty(Descendants<Picker>(panel));
    Assert.DoesNotContain(Descendants<Label>(panel), label => label.Text == second["id"]!.GetValue<string>());
    Assert.Single(Buttons("refund-refresh")).SendClicked();
    await PageTestWait.WaitUntilAsync(() => Descendants<Label>(panel)
        .Any(label => label.Text == localization.Localize(UiMessageKey.NativeSwiftRouteSurfaceNoResults)));
    Assert.Equal([HttpMethod.Get, HttpMethod.Post, HttpMethod.Get, HttpMethod.Get, HttpMethod.Get, HttpMethod.Get],
        handler.Requests.Select(item => item.Method));
  }
}
