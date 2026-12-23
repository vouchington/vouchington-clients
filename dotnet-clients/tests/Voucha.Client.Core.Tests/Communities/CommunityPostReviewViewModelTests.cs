using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Support;
using Xunit;
using static Voucha.Client.Core.Tests.Communities.CommunityDetailViewModelCoverageFixtures;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityPostReviewViewModelTests
{
  [Fact]
  public async Task ApproveAndRejectSendTheirOwnReview()
  {
    var service = new ScriptedCommunitiesService();
    SeedLoadResponseSet(service, CreateDetailResponse(hasMembership: true, hasPendingApplication: false));
    var viewModel = new CommunityDetailViewModel(service, new TestSessionStore(SessionSnapshotForTests.Authenticated));
    await viewModel.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.Moderation, TestContext.Current.CancellationToken);

    Assert.True(await viewModel.ApprovePostAsync("post-1", TestContext.Current.CancellationToken));
    Assert.True(await viewModel.RejectPostAsync("post-2", "spam", TestContext.Current.CancellationToken));

    Assert.Contains("post-1:approved:staff_approved:", service.MutationDetails);
    Assert.Contains("post-2:rejected:staff_rejected:spam", service.MutationDetails);
    Assert.Equal(LoadState.Loaded, viewModel.State);
  }
}
