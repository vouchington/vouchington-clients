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

  [Theory]
  [InlineData(CommunityDetailSurfaceSection.PinnedPosts, "pinned-posts", "pinned-posts")]
  [InlineData(CommunityDetailSurfaceSection.Applications, "applications", "applications")]
  [InlineData(CommunityDetailSurfaceSection.Invites, "invites", "invites")]
  [InlineData(CommunityDetailSurfaceSection.Settings, "saved-replies", "saved-replies")]
  [InlineData(CommunityDetailSurfaceSection.ModeratorVacation, "moderator-vacation", "moderator-vacation")]
  [InlineData(CommunityDetailSurfaceSection.AiAgents, "ai-agents", "ai-agents")]
  [InlineData(CommunityDetailSurfaceSection.Bans, "bans", "bans")]
  [InlineData(CommunityDetailSurfaceSection.Modmail, "modmail", "modmail")]
  public async Task ALateSectionAnswerLeavesTheHistoryThatReplacedIt(
      CommunityDetailSurfaceSection section, string path, string fixture)
  {
    var gate = new TaskCompletionSource();
    var (model, handler) = Model(
        new AccountStore(),
        gate.Task,
        request => request.RequestUri!.AbsolutePath.EndsWith($"/{path}", StringComparison.Ordinal),
        [
          .. Bootstrap(),
          new(ApiFixtureLoader.LoadResponse($"web.communities.{fixture}.default")),
          new(Page([new("history")], "cursor-2")),
          new(Page([])),
        ]);
    var first = model.LoadSurfaceAsync("community-1", section, TestContext.Current.CancellationToken);

    await model.SelectSectionAsync(CommunityDetailSurfaceSection.Modlog, TestContext.Current.CancellationToken);
    gate.SetResult();
    await first;

    Assert.Empty(model.PinnedPosts);
    Assert.Equal("history", Assert.Single(model.Moderation).Id);
    await model.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);
    Assert.Contains("cursor-2", handler.Requests[^1].PathAndQuery, StringComparison.Ordinal);
  }

  [Fact]
  public async Task ALateModmailThreadLeavesTheInboxThatReplacedIt()
  {
    var gate = new TaskCompletionSource();
    var (model, handler) = Model(
        new AccountStore(),
        gate.Task,
        request => request.RequestUri!.AbsolutePath.Contains("thread-1", StringComparison.Ordinal),
        [
          .. Bootstrap(),
          new(ApiFixtureLoader.LoadResponse("web.communities.modmail-messages.default")),
          .. Bootstrap(),
          new(ApiFixtureLoader.LoadResponse("web.communities.modmail.default")),
        ]);
    var first = model.LoadModmailThreadSurfaceAsync(
        "community-1", "thread-1", TestContext.Current.CancellationToken);
    await model.LoadSurfaceAsync(
        "community-1", CommunityDetailSurfaceSection.Modmail, TestContext.Current.CancellationToken);
    var inbox = model.Moderation.Select(row => row.Id).ToArray();
    var sent = handler.Requests.Count;

    gate.SetResult();
    await first;

    Assert.Equal(inbox, model.Moderation.Select(row => row.Id));
    Assert.Null(model.ModmailThreadHeader);
    Assert.Equal(sent, handler.Requests.Count);
  }

  [Theory]
  [InlineData(System.Net.HttpStatusCode.Forbidden)]
  [InlineData(System.Net.HttpStatusCode.NotFound)]
  public async Task ARefusedReinstateIsAFailureEvenWhenTheOfferIsGone(System.Net.HttpStatusCode status)
  {
    var (model, _) = await LoadAsync(
        Page([new("row", Post: """{"reinstate_source_key":"source-1"}""")]),
        new("{}", status), new(Page([new("row")])));

    Assert.False(await model.ReinstateModlogPostAsync("row", TestContext.Current.CancellationToken));

    Assert.Equal("Failed to save automod review", Text(model.ModlogReinstate.Result));
    Assert.Null(Assert.Single(model.Moderation).Modlog!.ReinstateSourceKey);
  }

  [Fact]
  public async Task ATimedOutReinstateThatWasAppliedIsNotAFailure()
  {
    var (model, _) = await LoadAsync(
        Page([new("row", Post: """{"reinstate_source_key":"source-1"}""")]),
        new("{}", System.Net.HttpStatusCode.RequestTimeout), new(Page([new("row")])));

    Assert.False(await model.ReinstateModlogPostAsync("row", TestContext.Current.CancellationToken));

    Assert.Null(model.ModlogReinstate.Result);
    Assert.Null(Assert.Single(model.Moderation).Modlog!.ReinstateSourceKey);
  }
}
