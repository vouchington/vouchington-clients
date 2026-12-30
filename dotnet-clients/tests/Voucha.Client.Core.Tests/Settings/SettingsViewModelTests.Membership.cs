using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;
using Voucha.Client.Core.Tests.NativeBilling;
using Xunit;

namespace Voucha.Client.Core.Tests.Settings;

public sealed partial class SettingsViewModelTests
{
  [Fact]
  public void PublicPlanCardsExplainTheContributionCapacityForEachTier()
  {
    var response = MembershipFixture.Decode<MembershipPlansResponse>("native.memberships.plans.default");
    var comparison = new MembershipPlanComparison(UiLocalization.English);
    var plans = comparison.Cards(Assert.IsType<MembershipBenefitCatalog>(response.BenefitCatalog));

    Assert.Equal(["Free", "Plus", "Pro"], plans.Select(plan => UiLocalization.English.Localize(plan.Name)));
    Assert.Equal(["Contribution capacity: Standard", "Contribution capacity: More", "Contribution capacity: Most"],
        plans.Select(plan => Assert.Single(plan.Benefits, benefit =>
            benefit.Text.StartsWith("Contribution capacity:", StringComparison.Ordinal)).Text));
  }

  [Fact]
  public async Task LoadAsyncMarksFreeAsTheCurrentPlanWhenNoMembershipExists()
  {
    var service = new FakeSettingsService { MembershipResponse = null };
    var viewModel = new SettingsViewModel(service);

    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Equal("Current plan: Free", viewModel.MembershipSummary);
    Assert.True(viewModel.MembershipPlanOptions.Single(item => item.Slug == "free").IsCurrentPlan);
    Assert.False(viewModel.MembershipPlanOptions.Single(item => item.Slug == "plus").IsCurrentPlan);
  }

  [Fact]
  public async Task LoadAsyncHumanizesActiveMembershipStatus()
  {
    var service = new FakeSettingsService { MembershipResponse = new MembershipResponse(FakeSettingsService.CreateMembership(status: "past_due")) };
    var viewModel = new SettingsViewModel(service);

    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Equal("Current plan: Pro · Past due", viewModel.MembershipSummary);
    Assert.True(viewModel.MembershipPlanOptions.Single(item => item.Slug == "pro").IsCurrentPlan);
  }

  [Fact]
  public async Task LoadAsyncTreatsPausedMembershipAsFreeEntitlement()
  {
    var service = new FakeSettingsService { MembershipResponse = new MembershipResponse(FakeSettingsService.CreateMembership(status: "paused")) };
    var viewModel = new SettingsViewModel(service);

    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Equal("Current plan: Free · Paused", viewModel.MembershipSummary);
    Assert.True(viewModel.MembershipPlanOptions.Single(item => item.Slug == "free").IsCurrentPlan);
    Assert.False(viewModel.MembershipPlanOptions.Single(item => item.Slug == "pro").IsCurrentPlan);
  }

  [Fact]
  public async Task MembershipPricesUseTheCurrencyMinorUnitExponent()
  {
    var service = new FakeSettingsService
    {
      MembershipPlansResponse = new MembershipPlansResponse(
          [new MembershipCatalogProduct(
              "sku-jpy",
              "pro",
              "month",
              [new MembershipCatalogProvider("stripe", "test", "voucha-web", "price-jpy", null, null, null, new Money(1234, "jpy"))])]),
    };
    var viewModel = new SettingsViewModel(service);

    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    var pro = viewModel.MembershipPlanOptions.Single(item => item.Slug == "pro");
    Assert.Equal("JPY\u00A01,234 monthly", pro.PriceOptions.Single().Label);
  }
}
