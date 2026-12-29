using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Households;
using Xunit;

namespace Voucha.Client.Core.Tests.Households;

public sealed class HouseholdLimitTests
{
  [Theory]
  [InlineData("HOUSEHOLD_LIMIT_REACHED", "You can't create another household.")]
  [InlineData("INDIVIDUAL_HOUSEHOLD_LIMIT_REACHED", "You can't create a household because you belong to too many households.")]
  [InlineData("HOUSEHOLD_MEMBER_LIMIT_REACHED", "This household can't take another member.")]
  public async Task CreationKeepsLocalizedLimitAndRemainsRetryable(string code, string expected)
  {
    var service = new FakeHouseholdService();
    service.HouseholdResults.Enqueue(() => Task.FromResult(FakeHouseholdService.Page()));
    service.CreateResults.Enqueue(() => throw Refusal(code));
    var model = new HouseholdViewModel(service, "me");
    await model.LoadAsync(TestContext.Current.CancellationToken);

    await model.CreateHouseholdAsync(TestContext.Current.CancellationToken);

    Assert.Equal(expected, model.MutationErrorMessage);
    model.OnUiLocaleChanged();
    Assert.Equal(expected, model.ExternalContentMutationError);
    Assert.True(model.CanCreate);
  }

  [Theory]
  [InlineData("INDIVIDUAL_HOUSEHOLD_LIMIT_REACHED", "You can't join another household.")]
  [InlineData("HOUSEHOLD_MEMBER_LIMIT_REACHED", "This household can't take another member.")]
  public async Task JoiningKeepsInvitationAndClearsLimitOnSuccess(string code, string expected)
  {
    var invitation = HouseholdInvitationsTestService.Invitation();
    var service = new HouseholdInvitationsTestService
    {
      Fetch = _ => Task.FromResult(HouseholdInvitationsTestService.Page(invitation)),
      Failure = Refusal(code),
    };
    using var model = new HouseholdInvitationsViewModel(service);
    await model.LoadAsync(TestContext.Current.CancellationToken);

    Assert.False(await model.AcceptAsync(invitation, TestContext.Current.CancellationToken));
    Assert.Equal(expected, model.Message);
    Assert.Equal(invitation, Assert.Single(model.Rows).Invitation);

    service.Failure = null;
    Assert.True(await model.AcceptAsync(invitation, TestContext.Current.CancellationToken));
    Assert.NotEqual(expected, model.Message);
    Assert.Empty(model.Rows);
  }

  [Fact]
  public async Task UnrelatedCreationFailuresKeepTheirMessageAndCancellationClearsIt()
  {
    var service = new FakeHouseholdService();
    service.HouseholdResults.Enqueue(() => Task.FromResult(FakeHouseholdService.Page()));
    service.CreateResults.Enqueue(() => throw new HttpRequestException("Disconnected"));
    service.CreateResults.Enqueue(() => throw new InvalidOperationException("Unavailable"));
    service.CreateResults.Enqueue(() => throw new OperationCanceledException());
    var model = new HouseholdViewModel(service, "me");
    await model.LoadAsync(TestContext.Current.CancellationToken);

    await model.CreateHouseholdAsync(TestContext.Current.CancellationToken);
    Assert.Equal("Disconnected", model.MutationErrorMessage);
    await model.CreateHouseholdAsync(TestContext.Current.CancellationToken);
    Assert.Equal("Unavailable", model.MutationErrorMessage);
    await model.CreateHouseholdAsync(TestContext.Current.CancellationToken);
    Assert.False(model.HasMutationError);
    Assert.True(model.CanCreate);
  }

  private static VouchaApiException Refusal(string code) =>
      new(HttpStatusCode.Conflict, $$"""{"code":"{{code}}"}""");
}
