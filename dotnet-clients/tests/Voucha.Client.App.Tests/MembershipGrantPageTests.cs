using System.Net;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Tests.Api;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.MembershipAdministration;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed partial class MembershipGrantPageTests
{
  [Fact]
  public async Task RetryRemainsVisibleForUserContentPlanError()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider()); _ = new Application();
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en")); var localization = new UiLocalization(controller);
    var model = new MembershipGrantViewModel(new ErrorService(), localization);
    await model.LoadPlansAsync(TestContext.Current.CancellationToken);
    var page = new MembershipGrantPage(model, localization, controller);
    Assert.True(Assert.Single(Descendants<Button>(page), value => value.AutomationId == "membership-grant-retry").IsVisible);
  }
  [Fact]
  public async Task RendersDedicatedLocalizedGrantControls()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(controller);
    var model = new MembershipGrantViewModel(new Service(), localization);
    await model.LoadPlansAsync(TestContext.Current.CancellationToken);
    var page = new MembershipGrantPage(model, localization, controller);

    Assert.Equal("Membership grants", page.Title);
    Assert.Single(Descendants<Entry>(page), value => value.AutomationId == "membership-grant-query");
    Assert.Single(Descendants<Entry>(page), value => value.AutomationId == "membership-grant-duration-days");
    Assert.Single(Descendants<Button>(page), value => value.AutomationId == "membership-grant-search");
    Assert.Single(Descendants<Button>(page), value => value.AutomationId == "membership-grant-submit");
    Assert.Single(Descendants<Button>(page), value => value.AutomationId == "membership-grant-retry");
    Assert.Contains(Descendants<Label>(page), value => value.TextColor == Colors.IndianRed);
    Assert.Contains(Descendants<Label>(page), value => value.TextColor == Colors.ForestGreen);
    Assert.Empty(Descendants<WebView>(page));
    var candidateButton = Assert.IsType<Button>(Assert.Single(Descendants<CollectionView>(page)).ItemTemplate.CreateContent());
    candidateButton.BindingContext = new UserSearchResult("user-without-username", null);
    Assert.Equal("user-without-username", candidateButton.Text);
    candidateButton.BindingContext = new UserSearchResult("user-with-username", "alice");
    Assert.Equal("alice", candidateButton.Text);

    controller.ApplySavedLocale("fr");
    Assert.Equal("Attributions d’abonnement", page.Title);

    var plan = Assert.Single(Descendants<Picker>(page), value => value.AutomationId == "membership-grant-plan");
    var sku = Assert.Single(Descendants<Picker>(page), value => value.AutomationId == "membership-grant-sku");
    plan.SelectedIndex = 0;
    Assert.Equal(MembershipGrantPlanSlug.Plus, model.SelectedPlan);
    Assert.Equal(MembershipGrantPlanSlug.Plus, ((MembershipGrantPlanOption)plan.SelectedItem).Value);
    sku.SelectedIndex = 0;
    Assert.NotNull(model.SelectedSku);
    Assert.Equal(model.SelectedSku, ((MembershipGrantSkuOption)sku.SelectedItem).Value);
    Assert.Contains("Annuel", ((IEnumerable<MembershipGrantSkuOption>)sku.ItemsSource).Last().Label, StringComparison.Ordinal);
    var skuOptions = ((IEnumerable<MembershipGrantSkuOption>)sku.ItemsSource).ToArray();
    Assert.Equal(3, skuOptions.Select(option => option.Label).Distinct().Count());
    Assert.Contains(skuOptions, option => option.Label.Contains("sku-monthly-a", StringComparison.Ordinal));
    Assert.Contains(skuOptions, option => option.Label.Contains("sku-monthly-b", StringComparison.Ordinal));

    model.SelectUser(new UserSearchResult("user-1", "alice"));
    model.DurationDays = "30";
    Assert.True(await model.GrantAsync(TestContext.Current.CancellationToken));
    Assert.Equal(
        localization.Localize(UiMessageKey.NativeSwiftMembershipMembershipGrantSuccess),
        Assert.Single(Descendants<Label>(page), value => value.TextColor == Colors.ForestGreen).Text);
    Assert.Empty(Assert.Single(Descendants<Label>(page), value => value.TextColor == Colors.IndianRed).Text);
    Assert.False(await model.GrantAsync(TestContext.Current.CancellationToken));
    Assert.Empty(Assert.Single(Descendants<Label>(page), value => value.TextColor == Colors.ForestGreen).Text);
    Assert.NotEmpty(Assert.Single(Descendants<Label>(page), value => value.TextColor == Colors.IndianRed).Text);

    page.Dispose();
    controller.ApplySavedLocale("es");
    Assert.Equal("Attributions d’abonnement", page.Title);
  }

  [Theory]
  [InlineData(HttpStatusCode.NoContent, null)]
  [InlineData(HttpStatusCode.BadGateway, "Check the invoice.")]
  [InlineData(HttpStatusCode.Conflict, "Check the invoice.")]
  [InlineData(HttpStatusCode.Conflict, null)]
  [InlineData(HttpStatusCode.Conflict, "   ")]
  public async Task RefundConfirmationKeepsWarningAndRequiresFreshReadAfterSubmission(HttpStatusCode status, string? explanation)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(controller);
    var model = new MembershipGrantViewModel(new Service(), localization);
    var session = new RefundSession();
    var open = ApiFixtureLoader.LoadResponse("web.memberships.refundable-charges.default");
    var later = open.Replace("019fafb8-a44c-73e2-890a-497ff3dd27a9", "019fafb8-a44c-73e2-890a-497ff3dd27aa", StringComparison.Ordinal);
    var refusal = new Dictionary<string, string> { ["code"] = "OTHER" };
    if (explanation is not null) refusal["message"] = explanation;
    var warning = ApiFixtureLoader.LoadResponse("web.memberships.refundable-charges.unavailable");
    using var handler = new RecordingHandler([
      new(warning),
      new(status == HttpStatusCode.NoContent ? "" : System.Text.Json.JsonSerializer.Serialize(refusal), status),
      new(status == HttpStatusCode.Conflict ? warning : open), new(later), new(open)]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var page = new MembershipGrantPage(model, localization, controller, new VouchaApiClient(http), session);
    var panel = Assert.Single(Descendants<MembershipRefundPanel>(page));
    Button Find(string id) => Assert.Single(Descendants<Button>(panel), item => item.AutomationId == id);
    void Has(string text) => Assert.Contains(Descendants<Label>(panel), label => label.Text == text);
    Button Review()
    {
      var reason = Assert.Single(Descendants<Picker>(panel));
      Assert.False(Find("refund-review").IsEnabled);
      reason.SelectedIndex = 1;
      Find("refund-review").SendClicked();
      Has(localization.Localize(UiMessageKey.SharedMembershipRefundDispute));
      return Find("refund-confirm");
    }
    panel.Start();
    Assert.False(panel.IsVisible);
    var candidate = Assert.IsType<Button>(Assert.Single(Descendants<CollectionView>(page)).ItemTemplate.CreateContent());
    candidate.BindingContext = new UserSearchResult("019fafb8-a44c-73e2-890a-497ff3dd27a6", "alice");
    candidate.SendClicked();
    await PageTestWait.WaitUntilAsync(() => Descendants<Picker>(panel).Any());
    Has(localization.Localize(UiMessageKey.ExtractedAdminMembershipRefundPanelChargesUnavailable));
    Has(localization.Localize(UiMessageKey.SharedMembershipRefundStopped));
    Has(localization.FormatCurrency(12m, "usd", 2, 2));
    Assert.Equal(localization.Localize(UiMessageKey.ExtractedAdminMembershipRefundPanelRetry), Find("refund-refresh").Text);
    var cancelled = Review();
    Find("refund-cancel").SendClicked();
    cancelled.SendClicked();
    var confirm = Review();
    Has(localization.Localize(UiMessageKey.SharedMembershipRefundDrop));
    Assert.Single(handler.Requests);
    confirm.SendClicked();
    confirm.SendClicked();
    await PageTestWait.WaitUntilAsync(() => Descendants<Button>(panel).Any(item => item.AutomationId == "refund-refresh"));
    if (status == HttpStatusCode.Conflict && !string.IsNullOrWhiteSpace(explanation)) Has(explanation);
    else Has(localization.Localize(status == HttpStatusCode.NoContent
        ? UiMessageKey.SharedMembershipRefundClosed : UiMessageKey.SharedMembershipRefundCloseFailed));
    Assert.Empty(Descendants<Picker>(panel));
    Assert.Equal("""{"reason":"lost_dispute"}""", Assert.Single(handler.Requests, r => r.Method == HttpMethod.Post).Body);
    Find("refund-refresh").SendClicked();
    await PageTestWait.WaitUntilAsync(() => Descendants<Picker>(panel).Any());
    if (status == HttpStatusCode.Conflict)
      Has(localization.Localize(UiMessageKey.ExtractedAdminMembershipRefundPanelChargesUnavailable));
    Assert.DoesNotContain(Descendants<Label>(panel), label => label.Text == "Check the invoice.");
    var stale = Review();
    model.SelectUser(new UserSearchResult("other", "other"));
    await PageTestWait.WaitUntilAsync(() => Descendants<Picker>(panel).Any());
    stale.SendClicked();
    var revoked = Review();
    session.Revoke();
    revoked.SendClicked();
    Assert.False(panel.IsVisible);
    Assert.Empty(Descendants<Label>(panel));
    Assert.Equal(status == HttpStatusCode.NoContent ? 5 : 4, handler.Requests.Count);
  }

  private sealed class RefundSession : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public SessionSnapshot Current { get; private set; } = new(new User("admin", "admin", Roles: ["administrator"]));
    public void Revoke()
    {
      Current = new(new User("admin", "admin", Roles: ["moderator"]));
      SessionChanged?.Invoke(this, new(Current));
    }
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }

  private static IEnumerable<T> Descendants<T>(Element root) where T : Element =>
      root.GetVisualTreeDescendants().OfType<T>();

  private sealed class Service : IMembershipAdministrationService
  {
    public Task<MembershipPlansResponse> FetchPlansAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new MembershipPlansResponse(
        [
          Product("sku-monthly-a", "monthly", "price-monthly-a"),
          Product("sku-monthly-b", "monthly", "price-monthly-b"),
          Product("sku-yearly", "yearly", "price-yearly"),
        ]));
    public Task<UsersSearchResponse> SearchUsersAsync(SearchUsersRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult(new UsersSearchResponse([], new PageInfo(null, false, null)));
    public Task<GrantMembershipResponse> GrantAsync(GrantMembershipBody body, CancellationToken cancellationToken = default) =>
        Task.FromResult(new GrantMembershipResponse(
            new MembershipGrantResult("grant"),
            new MembershipGrantResult("membership"),
            false));

    private static MembershipCatalogProduct Product(string id, string interval, string priceId) =>
        new(id, "plus", interval, [new MembershipCatalogProvider("stripe", "test", "voucha-web", priceId, null, null, null, new Money(500, "usd"))]);
  }

  private sealed class ErrorService : IMembershipAdministrationService
  {
    public Task<MembershipPlansResponse> FetchPlansAsync(CancellationToken cancellationToken = default) =>
        Task.FromException<MembershipPlansResponse>(new VouchaApiException(System.Net.HttpStatusCode.TooManyRequests, "{\"message\":\"Try later\"}"));
    public Task<UsersSearchResponse> SearchUsersAsync(SearchUsersRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<GrantMembershipResponse> GrantAsync(GrantMembershipBody body, CancellationToken cancellationToken = default) => throw new NotSupportedException();
  }
}
