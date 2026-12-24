using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed partial class CommunityModlogPostTests
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ALateSectionFailureLeavesWhatReplacedIt(bool reload)
  {
    var gate = new TaskCompletionSource();
    RecordedResponse[] newer = reload ? Bootstrap() : [];
    var (model, _) = Model(
        new AccountStore(),
        gate.Task,
        request => request.RequestUri!.AbsolutePath.EndsWith("/pinned-posts", StringComparison.Ordinal),
        [.. Bootstrap(), new("{}", System.Net.HttpStatusCode.InternalServerError), .. newer]);
    var first = model.LoadSurfaceAsync(
        "community-1", CommunityDetailSurfaceSection.PinnedPosts, TestContext.Current.CancellationToken);

    if (reload)
    {
      await model.LoadSurfaceAsync("community-1", cancellationToken: TestContext.Current.CancellationToken);
    }
    else
    {
      await model.SelectSectionAsync(CommunityDetailSurfaceSection.Overview, TestContext.Current.CancellationToken);
    }
    gate.SetResult();
    await first;

    Assert.Equal(LoadState.Loaded, model.State);
    Assert.Null(model.ErrorMessage);
  }

  [Fact]
  public async Task ALateModmailThreadFailureLeavesANewerLoad()
  {
    var gate = new TaskCompletionSource();
    var (model, _) = Model(
        new AccountStore(),
        gate.Task,
        request => request.RequestUri!.AbsolutePath.Contains("thread-1", StringComparison.Ordinal),
        [.. Bootstrap(), new("{}", System.Net.HttpStatusCode.InternalServerError), .. Bootstrap()]);
    var first = model.LoadModmailThreadSurfaceAsync(
        "community-1", "thread-1", TestContext.Current.CancellationToken);

    await model.LoadSurfaceAsync("community-1", cancellationToken: TestContext.Current.CancellationToken);
    gate.SetResult();
    await first;

    Assert.Equal(LoadState.Loaded, model.State);
    Assert.Null(model.ErrorMessage);
  }

  [Fact]
  public async Task ALoadMoreSentBeforeTheHistoryIsReadAgainAddsNothing()
  {
    var gate = new TaskCompletionSource();
    var (model, handler) = Model(
        new AccountStore(),
        gate.Task,
        request => request.RequestUri!.Query.Contains("cursor-1", StringComparison.Ordinal),
        [
          .. Bootstrap(),
          new(Page([new("row")], "cursor-1")),
          new(Page([new("older")])),
          new(Page([new("fresh")], "cursor-2")),
          new(Page([])),
        ]);
    await model.LoadSurfaceAsync(
        "community-1", CommunityDetailSurfaceSection.Modlog, TestContext.Current.CancellationToken);
    var more = model.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);

    await model.SelectSectionAsync(CommunityDetailSurfaceSection.Modlog, TestContext.Current.CancellationToken);
    gate.SetResult();
    await more;

    Assert.Equal("fresh", Assert.Single(model.Moderation).Id);
    await model.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);
    Assert.Contains("cursor-2", handler.Requests[^1].PathAndQuery, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(true, null)]
  [InlineData(false, "Failed to save automod review")]
  public async Task AnUnreadableReinstateReplyIsAFailureOnlyWhileTheOfferRemains(bool applied, string? message)
  {
    var offered = Page([new("row", Post: """{"reinstate_source_key":"source-1"}""")]);
    var (model, _) = await LoadAsync(
        offered, new("not json"), new(applied ? Page([new("row")]) : offered));

    Assert.False(await model.ReinstateModlogPostAsync("row", TestContext.Current.CancellationToken));

    Assert.Equal(message, Text(model.ModlogReinstate.Result));
    Assert.Equal(applied, Assert.Single(model.Moderation).Modlog!.ReinstateSourceKey is null);
    Assert.Null(model.ModlogReinstate.SendingRowId);
  }
}
