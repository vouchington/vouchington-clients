using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;
using static Voucha.Client.Core.Tests.Communities.CommunityDetailViewModelCoverageFixtures;

namespace Voucha.Client.Core.Tests.Communities;

internal sealed partial class ScriptedCommunitiesService
{
  public List<(string Method, string Community, string? From)> SlotRequests { get; } = [];
  public Queue<Task<CommunityClassifierSlotResponse>> SlotResponses { get; } = [];

  public Task<CommunityClassifierSlotResponse> FetchClassifierSlotAsync(string community, CancellationToken token) =>
      SlotRequest("GET", community);

  public Task<CommunityClassifierSlotResponse> ClaimClassifierSlotAsync(string community, string? from, CancellationToken token) =>
      SlotRequest("PUT", community, from);

  public Task<CommunityClassifierSlotResponse> ReleaseClassifierSlotAsync(string community, CancellationToken token) =>
      SlotRequest("DELETE", community);

  private Task<CommunityClassifierSlotResponse> SlotRequest(string method, string community, string? from = null)
  {
    SlotRequests.Add((method, community, from));
    return SlotResponses.Dequeue();
  }
}

public sealed class CommunityClassifierSlotTests
{
  private static CancellationToken Token => TestContext.Current.CancellationToken;
  private readonly ScriptedCommunitiesService service = new();
  private readonly Session session = new();

  private static CommunityClassifierSlotResponse Fixture(string name) =>
      JsonSerializer.Deserialize<CommunityClassifierSlotResponse>(
          ApiFixtureLoader.LoadResponse("web.communities.classifier-slot." + name), VouchaApiJson.Options)!;

  private async Task<CommunityDetailViewModel> OpenAsync(CommunityClassifierSlotResponse initial)
  {
    SeedLoadResponseSet(service, CreateDetailResponse(true, false, membershipRole: "owner"));
    service.AgentPromptsResponses.Enqueue(CommunityAgentPromptPagingTests.Fixture());
    service.SlotResponses.Enqueue(Task.FromResult(initial));
    var model = new CommunityDetailViewModel(service, session);
    await model.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.AgentPrompts, Token);
    await model.LoadClassifierSlotAsync(Token);
    Assert.Same(initial.ClassifierSlot, model.ClassifierSlot);
    return model;
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task MoveRequiresListedSourceAndConfirmationAndReloadsEvenAfterConflict(bool conflict)
  {
    var source = new CommunityClassifierSource("from", "Another community");
    var slot = Fixture("default").ClassifierSlot! with { CanClaim = false, CanMove = true, MoveSources = [source] };
    using var model = await OpenAsync(new(slot));
    await model.RequestClassifierSlotChangeAsync(slot, new(ClassifierSlotChange.Claim), Token);
    await model.RequestClassifierSlotChangeAsync(slot, new(ClassifierSlotChange.Release), Token);
    await model.RequestClassifierSlotChangeAsync(slot, new(ClassifierSlotChange.Move, new("unknown", "Another community")), Token);
    Assert.Null(model.SlotConfirmation);
    var move = new ClassifierSlotDecision(ClassifierSlotChange.Move, source);
    await model.RequestClassifierSlotChangeAsync(slot, move, Token);
    Assert.Same(move, model.SlotConfirmation);
    await model.ConfirmClassifierSlotChangeAsync(move, false, Token);
    Assert.Null(model.SlotConfirmation);
    Assert.Single(service.SlotRequests);
    service.SlotResponses.Enqueue(conflict
        ? Task.FromException<CommunityClassifierSlotResponse>(
            new VouchaApiException(HttpStatusCode.Conflict, """{"code":"CLASSIFIER_SLOT_PAUSED","message":"private"}"""))
        : Task.FromResult(Fixture("claim")));
    service.SlotResponses.Enqueue(Task.FromResult(Fixture("claim")));
    await model.RequestClassifierSlotChangeAsync(slot, move, Token);
    await model.ConfirmClassifierSlotChangeAsync(move, true, Token);
    Assert.Equal(("PUT", "community-1", "from"), service.SlotRequests[1]);
    Assert.Equal("GET", service.SlotRequests[2].Method);
    Assert.True(model.ClassifierSlot?.CanRelease);
    Assert.Equal(conflict ? UiMessageKey.ExtractedCommunitiesClassifierSlotPausedAtLimit :
        UiMessageKey.ExtractedCommunitiesClassifierSlotMoved, model.ClassifierSlotNotice);
    await model.RequestClassifierSlotChangeAsync(slot, move, Token);
    Assert.Null(model.SlotConfirmation);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ChangeInFlightIsExclusiveAndOldResultsDoNotCrossAccountOrSection(bool account)
  {
    using var model = await OpenAsync(Fixture("default"));
    var slot = model.ClassifierSlot!;
    var held = new TaskCompletionSource<CommunityClassifierSlotResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    service.SlotResponses.Enqueue(held.Task);
    var change = model.RequestClassifierSlotChangeAsync(slot, new(ClassifierSlotChange.Claim), Token);
    Assert.True(model.IsClassifierSlotBusy);
    await model.RequestClassifierSlotChangeAsync(slot, new(ClassifierSlotChange.Claim), Token);
    await model.LoadClassifierSlotAsync(Token);
    if (account) await session.SignOutAsync(Token);
    else await model.SelectSectionAsync(CommunityDetailSurfaceSection.Overview, Token);
    held.SetResult(Fixture("claim"));
    await change;
    Assert.Equal(["GET", "PUT"], service.SlotRequests.Select(request => request.Method));
    Assert.Null(model.ClassifierSlot);
    Assert.Null(model.ClassifierSlotNotice);
    Assert.False(model.IsClassifierSlotBusy);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ArchivalAndLostMembershipRecheckStatusAndInvalidatePendingDecision(bool archive)
  {
    using var model = await OpenAsync(Fixture("claim"));
    var release = new ClassifierSlotDecision(ClassifierSlotChange.Release);
    await model.RequestClassifierSlotChangeAsync(model.ClassifierSlot!, release, Token);
    Assert.Same(release, model.SlotConfirmation);
    if (archive)
    {
      service.SlotResponses.Enqueue(Task.FromResult(new CommunityClassifierSlotResponse(null)));
      Assert.True(await model.ArchiveAsync(Token));
    }
    else
    {
      service.SlotResponses.Enqueue(Task.FromException<CommunityClassifierSlotResponse>(new HttpRequestException("private")));
      SeedLoadResponseSet(service, CreateDetailResponse(false, false));
      await model.LoadAsync("community-1", Token);
    }
    await model.ConfirmClassifierSlotChangeAsync(release, true, Token);
    Assert.Null(model.ClassifierSlot);
    Assert.Null(model.SlotConfirmation);
    Assert.Equal(["GET", "GET"], service.SlotRequests.Select(request => request.Method));
  }

  [Fact]
  public async Task FailedReadAfterReleaseRequiresNewStatusBeforeAnotherDecision()
  {
    using var model = await OpenAsync(Fixture("claim"));
    var slot = model.ClassifierSlot!;
    var release = new ClassifierSlotDecision(ClassifierSlotChange.Release);
    service.SlotResponses.Enqueue(Task.FromResult(Fixture("release")));
    service.SlotResponses.Enqueue(Task.FromException<CommunityClassifierSlotResponse>(new HttpRequestException("private")));
    await model.RequestClassifierSlotChangeAsync(slot, release, Token);
    await model.ConfirmClassifierSlotChangeAsync(release, true, Token);
    Assert.Null(model.ClassifierSlot);
    Assert.Equal(UiMessageKey.ExtractedCommunitiesClassifierSlotReleased, model.ClassifierSlotNotice);
    await model.RequestClassifierSlotChangeAsync(slot, release, Token);
    Assert.Null(model.SlotConfirmation);
    service.SlotResponses.Enqueue(Task.FromResult(Fixture("default")));
    await model.LoadClassifierSlotAsync(Token);
    Assert.True(model.ClassifierSlot?.CanClaim);
    Assert.Null(model.ClassifierSlotNotice);
    Assert.Equal(["GET", "DELETE", "GET", "GET"], service.SlotRequests.Select(request => request.Method));
  }

  [Fact]
  public async Task ReadOnlyFailureReportsUnavailableUntilSessionEnds()
  {
    using var model = await OpenAsync(new(null));
    Assert.Equal(UiMessageKey.NativeDotnetGrowthUnavailable, model.ClassifierSlotNotice);
    service.SlotResponses.Enqueue(Task.FromException<CommunityClassifierSlotResponse>(new HttpRequestException("private")));
    await model.LoadClassifierSlotAsync(Token);
    Assert.Null(model.ClassifierSlot);
    Assert.Equal(UiMessageKey.NativeDotnetGrowthUnavailable, model.ClassifierSlotNotice);
    Assert.Equal(["GET", "GET"], service.SlotRequests.Select(request => request.Method));
    await session.SignOutAsync(Token);
    Assert.Null(model.ClassifierSlotNotice);
  }

  private sealed class Session : ISessionStore
  {
    public SessionSnapshot Current { get; private set; } = SessionSnapshotForTests.Authenticated;
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default)
    {
      Current = SessionSnapshot.Anonymous;
      SessionChanged?.Invoke(this, new(Current));
      return Task.CompletedTask;
    }
  }
}
