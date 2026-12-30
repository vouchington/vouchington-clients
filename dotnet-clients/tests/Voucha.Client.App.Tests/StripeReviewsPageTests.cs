using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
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
    var handler = new ReviewHandler();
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
    Assert.Equal(2, handler.Reads);
    Assert.Equal(0, handler.Writes);
  }

  [Fact]
  public void PriceMismatchRestoresAllFiveFieldsWithoutReplayingTheDecision()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var handler = new ReviewHandler();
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
    Assert.Equal(1, handler.Writes);
    foreach (var (id, value) in values) Assert.Equal(value, Input(id).Text);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page),
        label => label.Text == new UiLocalization(locale).Localize(UiMessageKey.SharedMembershipStripeReviewInvalid));
    Tap("Create reversal case");
    Assert.Equal(1, handler.Writes);
  }

  private sealed class ReviewHandler : HttpMessageHandler
  {
    public int Reads { get; private set; }
    public int Writes { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Get) Reads++;
      else
      {
        Writes++;
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.BadRequest)
        {
          Content = new StringContent("""{"code":"INVALID_INPUT"}"""),
          RequestMessage = request,
        });
      }
      return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
      {
        Content = new StringContent(Fixture(Reads == 1 ? "native.admin.stripe-reviews.page" : "native.admin.stripe-reviews.detail")),
        RequestMessage = request,
      });
    }
  }
}
