using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
  [Fact]
  public void AdministratorCanInspectAndCancelDismissalBeforeAnyWrite()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var handler = new RecordingHandler([
        new(Fixture("native.admin.stripe-reviews.page")),
        new(Fixture("native.admin.stripe-reviews.detail")),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var session = new MutableStaffSessionStore();
    session.SetCurrent(new(new User("admin", "admin", Roles: ["administrator"])));
    var page = new StripeReviewsPage(new VouchaApiClient(http), session, new UiLocalization(locale), locale);
    Button Find(string label) => Assert.Single(VisualTreeElements.Descendants<Button>(page), button => button.Text == label);

    typeof(StripeReviewsPage).GetMethod("OnAppearing",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly,
        null, Type.EmptyTypes, null)!.Invoke(page, null);
    ((IButtonController)Find("Invoice in_fixture_collision")).SendClicked();
    Assert.Contains(VisualTreeElements.Descendants<Entry>(page), field => field.AutomationId == "stripe-price");
    ((IButtonController)Find("Close without reversal")).SendClicked();
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label =>
        label.Text == "Check the invoice and your decision before confirming. This closes the review.");
    ((IButtonController)Find("Cancel")).SendClicked();
    Assert.NotNull(Find("Create reversal case"));
    Assert.Equal([HttpMethod.Get, HttpMethod.Get], handler.Requests.Select(request => request.Method));
  }

  [Fact]
  public void PriceMismatchRestoresAllFiveFieldsWithoutReplayingTheDecision()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var handler = new RecordingHandler([
        new(Fixture("native.admin.stripe-reviews.page")),
        new(Fixture("native.admin.stripe-reviews.detail")),
        new("""{"code":"INVALID_INPUT"}""", HttpStatusCode.BadRequest),
        new(Fixture("native.admin.stripe-reviews.reversal")),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var session = new MutableStaffSessionStore();
    session.SetCurrent(new(new User("admin", "admin", Roles: ["administrator"])));
    var page = new StripeReviewsPage(new VouchaApiClient(http), session, new UiLocalization(locale), locale);
    void Tap(string title) => ((IButtonController)Assert.Single(VisualTreeElements.Descendants<Button>(page),
        button => button.Text == title)).SendClicked();
    Entry Input(string id) => Assert.Single(VisualTreeElements.Descendants<Entry>(page), field => field.AutomationId == id);
    typeof(StripeReviewsPage).GetMethod("OnAppearing",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly,
        null, Type.EmptyTypes, null)!.Invoke(page, null);
    Tap("Invoice in_fixture_collision");
    var values = new Dictionary<string, string>
    {
      ["stripe-price"] = "price_wrong",
      ["stripe-currency"] = "USD",
      ["stripe-amount"] = "1250",
      ["stripe-start"] = "2026-11-01 00:00:00",
      ["stripe-end"] = "2026-12-01 00:00:00",
    };
    foreach (var (id, value) in values) Input(id).Text = value;
    Tap("Create reversal case");
    Tap("Create reversal case");
    string[] SubmittedPrices() => handler.Requests.Where(request => request.Method == HttpMethod.Post)
        .Select(request => JsonNode.Parse(request.Body!)!["stripe_price_id"]!.GetValue<string>()).ToArray();
    Assert.Equal(["price_wrong"], SubmittedPrices());
    foreach (var (id, value) in values)
    {
      var field = Input(id);
      Assert.Equal(value, field.Text);
      Assert.True(field.IsEnabled);
      Assert.False(field.IsReadOnly);
    }
    Assert.Contains(VisualTreeElements.Descendants<Label>(page),
        label => label.Text == new UiLocalization(locale).Localize(UiMessageKey.SharedMembershipStripeReviewInvalid));
    Input("stripe-price").Text = "price_fixture_pro";
    Tap("Create reversal case");
    Assert.True(Input("stripe-price").IsReadOnly);
    Assert.Equal(["price_wrong"], SubmittedPrices());
    Tap("Create reversal case");
    Assert.Equal(["price_wrong", "price_fixture_pro"], SubmittedPrices());
    Assert.Contains(VisualTreeElements.Descendants<Label>(page),
        label => label.Text == new UiLocalization(locale).Localize(UiMessageKey.SharedMembershipStripeReviewCaseCreated));
  }
}
