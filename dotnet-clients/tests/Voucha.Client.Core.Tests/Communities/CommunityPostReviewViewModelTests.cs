using Voucha.Client.Core.Api;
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

    Assert.True(await viewModel.ApprovePostAsync("post-1", "v1", TestContext.Current.CancellationToken));
    Assert.True(await viewModel.RejectPostAsync("post-2", CommunityPostRejection.ModeratorReason("spam", "v1"), TestContext.Current.CancellationToken));

    Assert.Contains("post-1:approved:staff_approved:", service.MutationDetails);
    Assert.Contains("post-2:rejected:staff_rejected:spam", service.MutationDetails);
    Assert.Equal(LoadState.Loaded, viewModel.State);
  }

  [Theory]
  [InlineData("", 1000, "", true)]
  [InlineData("", 1001, "", false)]
  [InlineData("  ", 1000, "\n", true)]
  [InlineData("😀", 998, "", true)]
  [InlineData("😀", 999, "", false)]
  public void ModerationReasonLimitCountsTrimmedUtf16Units(string prefix, int length, string suffix, bool fits) =>
      Assert.Equal(fits, CommunityDetailViewModel.FitsModerationReason(prefix + new string('a', length) + suffix));
}
