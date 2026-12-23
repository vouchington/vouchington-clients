using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Households;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Households;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class HouseholdPageFinancialAccessTests
{
  [Fact]
  public async Task TheMemberChangesAccessFromTheRenderedRow()
  {
    var service = new FakeHouseholdService();
    var model = await LoadAsync(service, "other", false);
    var page = CreatePage(model);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page),
        label => label.Text == Text(UiMessageKey.SettingsHouseholdFinancialAccessYouNotAllowed));

    Assert.Single(Buttons(page, UiMessageKey.SettingsHouseholdFinancialAccessAllow)).SendClicked();
    await PageTestWait.WaitUntilAsync(() => Buttons(page, UiMessageKey.SettingsHouseholdFinancialAccessRemove).Length == 1);

    Assert.Equal([("home", true)], service.FinancialAccessCalls);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page),
        label => label.IsVisible && label.Text == Text(UiMessageKey.SettingsHouseholdFinancialAccessAllowedToast));
  }

  [Theory]
  [InlineData("me", true)]
  [InlineData("other", null)]
  public async Task TheOwnerAndAnotherMemberGetNoControl(string ownerId, bool? granted)
  {
    var page = CreatePage(await LoadAsync(new FakeHouseholdService(), ownerId, granted));

    Assert.DoesNotContain(Buttons(page, UiMessageKey.SettingsHouseholdFinancialAccessAllow), button => button.IsVisible);
    Assert.DoesNotContain(Buttons(page, UiMessageKey.SettingsHouseholdFinancialAccessRemove), button => button.IsVisible);
    Assert.Equal(granted is not null, VisualTreeElements.Descendants<Label>(page).Any(label =>
        label.IsVisible && label.Text == Text(UiMessageKey.SettingsHouseholdFinancialAccessMemberAllowed)));
  }

  private static async Task<HouseholdViewModel> LoadAsync(FakeHouseholdService service, string ownerId, bool? granted)
  {
    service.HouseholdResults.Enqueue(() => Task.FromResult(FakeHouseholdService.Page(
        FakeHouseholdService.Household("home", ownerId))));
    service.MembershipResults["home"] = new([
      () => Task.FromResult(FakeHouseholdService.Members(
          FakeHouseholdService.Membership("a", "home") with { FinancialAccessGranted = granted })),
    ]);
    var model = new HouseholdViewModel(service, "me");
    await model.LoadAsync(TestContext.Current.CancellationToken);
    return model;
  }

  private static string Text(UiMessageKey key) => UiLocalization.English.Localize(key);

  private static Button[] Buttons(ContentPage page, UiMessageKey key) =>
      VisualTreeElements.Descendants<Button>(page).Where(button => button.Text == Text(key)).ToArray();

  private static HouseholdPage CreatePage(HouseholdViewModel model)
  {
    DispatcherProvider.SetCurrent(new ImmediateTimerDispatcherProvider(ImmediateTimerStart.RemainRunningWhenRepeating));
    var application = new Application();
    foreach (var key in UiMessageKey.All) application.Resources[key.Value] = Text(key);
    application.Resources["Headline"] = new Style(typeof(Label));
    application.Resources["Metadata"] = new Style(typeof(Label));
    return new HouseholdPage(model);
  }
}
