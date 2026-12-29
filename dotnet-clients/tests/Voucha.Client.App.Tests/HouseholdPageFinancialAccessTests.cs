using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Households;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Households;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class HouseholdPageFinancialAccessTests
{
  [Theory]
  [InlineData("HOUSEHOLD_LIMIT_REACHED", "You can't create another household.")]
  [InlineData("INDIVIDUAL_HOUSEHOLD_LIMIT_REACHED", "You can't create a household because you belong to too many households.")]
  [InlineData("HOUSEHOLD_MEMBER_LIMIT_REACHED", "This household can't take another member.")]
  public async Task CreateExplainsLimitsAndKeepsTheFormAvailable(string code, string expected)
  {
    var service = new FakeHouseholdService();
    service.CreateResults.Enqueue(() => throw new VouchaApiException(
        System.Net.HttpStatusCode.Conflict, $$"""{"code":"{{code}}"}"""));
    using var model = new HouseholdViewModel(service, "me");
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var page = CreatePage(model);
    Assert.Single(Buttons(page, UiMessageKey.NativeSwiftHouseholdsBookmarksCreateHousehold)).SendClicked();
    await PageTestWait.WaitUntilAsync(() => model.HasMutationError && !model.IsCreating);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.IsVisible && label.Text == expected);
    Assert.True(model.CanCreate);
    Assert.Empty(service.CreateResults);
  }

  [Fact]
  public async Task SharedHouseholdRendersEmbeddedMembersAndResumesTheirCursor()
  {
    var home = FakeHouseholdService.Household("shared", "other");
    var service = new FakeHouseholdService();
    service.AccessHouseholdResults[HouseholdAccess.Member] = new([
      () => Task.FromResult(FakeHouseholdService.PageWithMore("homes", home) with
      {
        MembershipPages = new Dictionary<string, HouseholdMembershipsResponse>
        {
          [home.Id] = FakeHouseholdService.MembersWithMore("members+/=", FakeHouseholdService.Membership("a", home.Id, "alice")),
        },
      }),
      () => Task.FromResult(FakeHouseholdService.Page(home) with
      {
        MembershipPages = new Dictionary<string, HouseholdMembershipsResponse> { [home.Id] = FakeHouseholdService.Members() },
      }),
    ]);
    service.MembershipResults[home.Id] = new([
      () => Task.FromResult(FakeHouseholdService.Members(FakeHouseholdService.Membership("b", home.Id, "bob"))),
    ]);
    using var model = new HouseholdViewModel(service, "me");
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var page = CreatePage(model);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "@alice");
    await model.LoadMoreMemberHouseholdsAsync(TestContext.Current.CancellationToken);
    Assert.True(Assert.Single(model.Sections).HasMoreMembers);
    Assert.Empty(service.MembershipCalls);
    await model.LoadMembershipsAsync(home.Id, TestContext.Current.CancellationToken);
    Assert.Equal("members+/=", Assert.Single(service.MembershipCursors));
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "@alice");
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "@bob");
  }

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
