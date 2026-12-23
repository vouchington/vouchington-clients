using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Households;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Households;

public sealed class HouseholdFinancialAccessTests
{
  [Fact]
  public async Task AllowingAndRemovingShowTheConfirmedState()
  {
    var context = await CreateContextAsync(false);

    await context.ChangeAsync(true);
    Assert.True(context.Granted("first"));
    Assert.Equal(Text(UiMessageKey.SettingsHouseholdFinancialAccessAllowedToast),
        context.Section.LocalizedFinancialAccessSuccess);
    Assert.False(context.Section.HasFinancialAccessFailure);

    await context.ChangeAsync(false);
    Assert.False(context.Granted("first"));
    Assert.Equal(Text(UiMessageKey.SettingsHouseholdFinancialAccessRemovedToast),
        context.Section.LocalizedFinancialAccessSuccess);
    Assert.Equal([("first", true), ("first", false)], context.Service.FinancialAccessCalls);
    Assert.Equal([1L, 1L], context.Service.FinancialAccessEpochs);
  }

  [Fact]
  public async Task AChangeAppliesToEveryHouseholdOfTheSameOwnerOnly()
  {
    var context = await CreateContextAsync(false);

    await context.ChangeAsync(true);

    Assert.True(context.Granted("second"));
    Assert.False(context.Granted("unrelated"));
    Assert.False(context.SectionFor("second").HasFinancialAccessSuccess);
  }

  [Fact]
  public async Task ARefusedChangeKeepsTheStateAndShowsTheServerReason()
  {
    var context = await CreateContextAsync(false);
    context.Service.FinancialAccessResult = () => Task.FromException(new VouchaApiException(
        HttpStatusCode.Forbidden, """{"message":"Account suspended"}"""));
    var reads = context.Service.MembershipCalls.Count;

    await context.ChangeAsync(true);

    Assert.False(context.Granted("first"));
    Assert.False(context.Granted("second"));
    Assert.Equal(reads, context.Service.MembershipCalls.Count);
    Assert.Equal(Text(UiMessageKey.SettingsHouseholdFinancialAccessUpdateFailed),
        context.Section.LocalizedFinancialAccessFailure);
    Assert.Equal("Account suspended", context.Section.ExternalContentFinancialAccessError);
    Assert.True(context.Member.CanChangeFinancialAccess);
  }

  [Theory]
  [InlineData(true, true)]
  [InlineData(false, false)]
  public async Task AnUnknownResultIsReadAgain(bool serverApplied, bool succeeded)
  {
    var context = await CreateContextAsync(false);
    context.Service.FinancialAccessResult = () =>
    {
      context.SetServerState(serverApplied);
      return Task.FromException(new HttpRequestException("connection lost"));
    };

    await context.ChangeAsync(true);

    Assert.Equal(serverApplied, context.Granted("first"));
    Assert.Equal(serverApplied, context.Granted("second"));
    Assert.Equal(succeeded, context.Section.HasFinancialAccessSuccess);
    Assert.Equal(!succeeded, context.Section.HasFinancialAccessFailure);
    Assert.False(context.Section.HasFinancialAccessError);
  }

  [Fact]
  public async Task NoStateIsShownWhenTheStateCannotBeReadAgain()
  {
    var context = await CreateContextAsync(false);
    context.Service.FinancialAccessResult = () =>
    {
      foreach (var id in new[] { "first", "second" })
        context.Service.MembershipResults[id].Enqueue(
            () => Task.FromException<HouseholdMembershipsResponse>(new HttpRequestException("offline")));
      return Task.FromException(new TaskCanceledException());
    };

    await context.ChangeAsync(true);

    Assert.Empty(context.Section.Members);
    Assert.Empty(context.SectionFor("second").Members);
    Assert.True(context.Section.HasError);
    Assert.True(context.Section.HasFinancialAccessFailure);
  }

  [Fact]
  public async Task NullShowsNothingAndSendsNothing()
  {
    var context = await CreateContextAsync(null);

    Assert.False(context.Member.ShowsFinancialAccess);
    Assert.False(context.Member.ShowsFinancialAccessControl);
    Assert.Empty(context.Member.LocalizedFinancialAccessStatus);
    await context.ChangeAsync(true);
    Assert.Empty(context.Service.FinancialAccessCalls);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void TheOwnerSeesTheStateWithoutAControl(bool granted)
  {
    var row = HouseholdMemberRow.FromMembership(Membership("owned", granted), canRemove: true);

    Assert.True(row.ShowsFinancialAccess);
    Assert.False(row.ShowsFinancialAccessControl);
    Assert.Equal(Text(granted
        ? UiMessageKey.SettingsHouseholdFinancialAccessMemberAllowed
        : UiMessageKey.SettingsHouseholdFinancialAccessMemberNotAllowed), row.LocalizedFinancialAccessStatus);
  }

  [Fact]
  public async Task ASecondChangeWaitsAndAPageRequestedBeforeTheAnswerIsReadAgain()
  {
    var context = await CreateContextAsync(false);
    var answer = new TaskCompletionSource();
    context.Service.FinancialAccessResult = () => answer.Task;
    var second = context.SectionFor("second");

    var change = context.ChangeAsync(true);
    Assert.False(context.Member.CanChangeFinancialAccess);
    Assert.False(second.Members.Single().CanChangeFinancialAccess);
    await context.ViewModel.SetFinancialAccessAsync(second, second.Members.Single(), true,
        TestContext.Current.CancellationToken);
    Assert.Single(context.Service.FinancialAccessCalls);

    second.ForgetMembers();
    context.SetServerState(true);
    answer.SetResult();
    await change;

    Assert.True(context.Granted("second"));
    Assert.True(second.Members.Single().CanChangeFinancialAccess);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task AnAnswerAfterAnAccountSwitchIsNotApplied(bool succeeds)
  {
    var context = await CreateContextAsync(false);
    var answer = new TaskCompletionSource();
    context.Service.FinancialAccessResult = () => answer.Task;
    var reads = context.Service.MembershipCalls.Count;

    var change = context.ChangeAsync(true);
    context.Session.Change("next", 2);
    if (succeeds) answer.SetResult();
    else answer.SetException(new HttpRequestException("connection lost"));
    await change;

    Assert.False(context.Granted("first"));
    Assert.False(context.Section.HasFinancialAccessSuccess);
    Assert.False(context.Section.HasFinancialAccessFailure);
    Assert.Equal(reads, context.Service.MembershipCalls.Count);

    await context.ChangeAsync(true);
    Assert.Single(context.Service.FinancialAccessCalls);
  }

  [Fact]
  public async Task AChangeRetiresTheNoticeOfEveryHouseholdOfTheSameOwner()
  {
    var context = await CreateContextAsync(false);
    var second = context.SectionFor("second");
    await context.ChangeAsync(true);

    await context.ViewModel.SetFinancialAccessAsync(second, second.Members.Single(), false,
        TestContext.Current.CancellationToken);

    Assert.False(context.Section.HasFinancialAccessSuccess);
    Assert.True(second.HasFinancialAccessSuccess);
  }

  [Fact]
  public async Task ASessionRejectionAfterAnAccountSwitchEndsQuietly()
  {
    var context = await CreateContextAsync(false);
    var reads = context.Service.MembershipCalls.Count;
    context.Service.FinancialAccessResult = () =>
    {
      context.Session.Change("next", 2);
      return Task.FromException(new UnauthorizedAccessException());
    };

    await context.ChangeAsync(true);

    Assert.False(context.Section.HasFinancialAccessFailure);
    Assert.Equal(reads, context.Service.MembershipCalls.Count);
  }

  [Fact]
  public async Task ASessionRejectionForTheSameAccountReadsTheStateAgain()
  {
    var context = await CreateContextAsync(false);
    context.Service.FinancialAccessResult = () =>
    {
      context.SetServerState(false);
      return Task.FromException(new UnauthorizedAccessException());
    };

    await context.ChangeAsync(true);

    Assert.False(context.Granted("first"));
    Assert.True(context.Section.HasFinancialAccessFailure);
  }

  [Fact]
  public async Task AReadThatAnswersAfterAnAccountSwitchIsDiscarded()
  {
    var context = await CreateContextAsync(false);
    context.Service.FinancialAccessResult = () =>
    {
      foreach (var id in new[] { "first", "second" })
        context.Service.MembershipResults[id] = new([
          () =>
          {
            context.Session.Change("next", 2);
            return Task.FromResult(FakeHouseholdService.Members(Membership(id, true)));
          },
        ]);
      return Task.FromException(new HttpRequestException("connection lost"));
    };

    await context.ChangeAsync(true);

    Assert.Empty(context.Section.Members);
    Assert.False(context.Section.HasFinancialAccessSuccess);
    Assert.False(context.Section.HasFinancialAccessFailure);
  }

  [Fact]
  public async Task ASectionReadThatWouldStartAfterAnAccountSwitchIsNotApplied()
  {
    var context = await CreateContextAsync(false);
    context.Service.FinancialAccessResult = () =>
    {
      context.SetServerState(true);
      context.Service.MembershipResults["first"] = new([
        () =>
        {
          context.Session.Change("next", 2);
          return Task.FromResult(FakeHouseholdService.Members(Membership("first", true)));
        },
      ]);
      return Task.FromException(new HttpRequestException("connection lost"));
    };
    var reads = context.Service.MembershipCalls.Count;

    await context.ChangeAsync(true);

    Assert.Empty(context.Section.Members);
    Assert.Empty(context.SectionFor("second").Members);
    Assert.Equal(reads + 1, context.Service.MembershipCalls.Count);
  }

  [Fact]
  public async Task TheInitialLoadStopsReadingMembersAfterAnAccountSwitch()
  {
    var service = new FakeHouseholdService();
    service.HouseholdResults.Enqueue(() => Task.FromResult(FakeHouseholdService.Page(
        FakeHouseholdService.Household("first", "owner"),
        FakeHouseholdService.Household("second", "owner"))));
    var session = new DeletionSessionStore();
    session.Change("me", 1);
    service.MembershipResults["first"] = new([
      () =>
      {
        session.Change("next", 2);
        return Task.FromResult(FakeHouseholdService.Members(Membership("first", true)));
      },
    ]);
    service.MembershipResults["second"] = new([
      () => Task.FromResult(FakeHouseholdService.Members(Membership("second", true))),
    ]);
    var viewModel = new HouseholdViewModel(service, "me", sessionStore: session);

    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    Assert.All(viewModel.Sections, section => Assert.Empty(section.Members));
    Assert.Single(service.MembershipCalls);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task AReadThatFailsAfterAnAccountSwitchShowsNoError(bool refused)
  {
    var context = await CreateContextAsync(false);
    context.Service.FinancialAccessResult = () =>
    {
      context.Service.MembershipResults["first"] = new([
        () =>
        {
          context.Session.Change("next", 2);
          return Task.FromException<HouseholdMembershipsResponse>(refused
              ? new VouchaApiException(HttpStatusCode.Forbidden, "{}")
              : new HttpRequestException("offline"));
        },
      ]);
      return Task.FromException(new HttpRequestException("connection lost"));
    };

    await context.ChangeAsync(true);

    Assert.False(context.Section.HasError);
    Assert.False(context.Section.HasFinancialAccessFailure);
  }

  [Fact]
  public async Task ALaterPageIsNotReadForAnotherAccount()
  {
    var context = await CreateContextAsync(false);
    context.Section.ForgetMembers();
    context.Session.Change("next", 2);
    var reads = context.Service.MembershipCalls.Count;

    await context.ViewModel.LoadMembershipsAsync("first", TestContext.Current.CancellationToken);

    Assert.Empty(context.Section.Members);
    Assert.Equal(reads, context.Service.MembershipCalls.Count);
  }

  [Fact]
  public async Task SectionsReplacedDuringAChangeStayDisabled()
  {
    var context = await CreateContextAsync(false);
    var answer = new TaskCompletionSource();
    context.Service.FinancialAccessResult = () => answer.Task;
    var change = context.ChangeAsync(true);

    context.Service.HouseholdResults.Enqueue(() => Task.FromResult(FakeHouseholdService.Page()));
    await context.ViewModel.LoadAsync(TestContext.Current.CancellationToken);
    context.Service.HouseholdResults.Enqueue(() => Task.FromResult(FakeHouseholdService.Page(
        FakeHouseholdService.Household("first", "owner"))));
    context.SetServerState(false);
    await context.ViewModel.LoadAsync(TestContext.Current.CancellationToken);

    Assert.False(context.Member.CanChangeFinancialAccess);
    answer.SetResult();
    await change;
    Assert.True(context.Member.CanChangeFinancialAccess);
  }

  private static string Text(UiMessageKey key) => UiLocalization.English.Localize(key);

  private static HouseholdMembership Membership(string householdId, bool? granted) =>
      FakeHouseholdService.Membership($"member-{householdId}", householdId) with { FinancialAccessGranted = granted };

  private static async Task<Context> CreateContextAsync(bool? granted)
  {
    var service = new FakeHouseholdService();
    service.HouseholdResults.Enqueue(() => Task.FromResult(FakeHouseholdService.Page(
        FakeHouseholdService.Household("first", "owner"),
        FakeHouseholdService.Household("second", "owner"),
        FakeHouseholdService.Household("unrelated", "someone-else"))));
    var session = new DeletionSessionStore();
    session.Change("me", 1);
    var context = new Context(service, new HouseholdViewModel(service, "me", sessionStore: session), session);
    context.SetServerState(granted);
    service.MembershipResults["unrelated"] = new([
      () => Task.FromResult(FakeHouseholdService.Members(Membership("unrelated", granted))),
    ]);
    await context.ViewModel.LoadAsync(TestContext.Current.CancellationToken);
    return context;
  }

  private sealed record Context(FakeHouseholdService Service, HouseholdViewModel ViewModel, DeletionSessionStore Session)
  {
    private bool? serverState;

    public HouseholdSection Section => SectionFor("first");
    public HouseholdMemberRow Member => Section.Members.Single();
    public HouseholdSection SectionFor(string id) => ViewModel.Sections.Single(section => section.Id == id);
    public bool? Granted(string id) => SectionFor(id).Members.Single().Membership.FinancialAccessGranted;

    public Task ChangeAsync(bool granted) =>
        ViewModel.SetFinancialAccessAsync(Section, Member, granted, TestContext.Current.CancellationToken);

    /// <summary>What the next membership reads of the shared owner's households return.</summary>
    public void SetServerState(bool? granted)
    {
      serverState = granted;
      foreach (var id in new[] { "first", "second" })
        Service.MembershipResults[id] = new([
          () => Task.FromResult(FakeHouseholdService.Members(Membership(id, serverState))),
        ]);
    }
  }
}
