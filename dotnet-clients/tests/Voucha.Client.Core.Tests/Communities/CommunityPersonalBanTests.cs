using Voucha.Client.Core.Communities;
using Xunit;
using static Voucha.Client.Core.Tests.Communities.CommunityDetailViewModelCoverageFixtures;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityPersonalBanTests
{
  [Fact]
  public async Task ActiveBanBlocksJoinAtTheActionUntilTheNextUnbannedDetail()
  {
    var service = new ScriptedCommunitiesService();
    var detail = CreateDetailResponse(hasMembership: false, hasPendingApplication: false);
    SeedLoadResponseSet(service, detail with { HasActiveBan = true }, detail with { HasActiveBan = false });
    using var model = new CommunityDetailViewModel(service, new TestSessionStore(SessionSnapshotForTests.Authenticated));
    var token = TestContext.Current.CancellationToken;
    await model.LoadAsync("community-1", token);
    Assert.True(model.HasActiveBan);
    Assert.False(model.CanJoin);
    Assert.False(await model.JoinAsync(token));
    Assert.Empty(service.MutationCalls);
    await model.LoadAsync("community-1", token);
    Assert.False(model.HasActiveBan);
    Assert.True(model.CanJoin);
  }
}
