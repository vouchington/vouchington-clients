using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.NewsFeeds;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed partial class NewsFeedsViewModelTests
{
  [Theory]
  [InlineData(true, true)]
  [InlineData(true, false)]
  [InlineData(false, true)]
  [InlineData(false, false)]
  public async Task ReappearingArticleKeepsFreshContentAndTheSuccessfulWriteInBothOrders(bool read, bool writeFirst)
  {
    var token = TestContext.Current.CancellationToken;
    var service = new OverlappingReader(!read);
    using var model = new RssFeedItemDetailViewModel(service, Article.Id, NewsFeedItemKind.Article, sessionStore: new ReaderSession());
    var writing = model.LoadAsync(token);
    if (!read)
    {
      await writing;
      writing = model.ChangeReadAsync(token);
    }
    model.Deactivate();
    Assert.False(model.HasDetail);
    var returning = model.EnsureViewerAsync(token);
    if (writeFirst)
    {
      service.CompleteWrite.SetResult();
      await writing;
    }
    service.CompleteFetch.SetResult(new(Article with { Title = "Current", IsRead = !read }, null));
    await returning;
    if (!writeFirst)
    {
      Assert.False(model.ReadActionEnabled);
      service.CompleteWrite.SetResult();
      await writing;
    }
    Assert.Equal("Current", model.UserContentTitle);
    Assert.Equal(read, model.Detail?.Item.IsRead);
    Assert.True(model.ReadActionEnabled);
    Assert.Equal([read], service.Writes);
  }

  [Theory]
  [InlineData(true, false)]
  [InlineData(false, false)]
  [InlineData(true, true)]
  [InlineData(false, true)]
  public async Task HeldWriteFailureIsOnlyShownToTheReaderWhoOpenedTheArticle(bool writeFirst, bool newSession)
  {
    var token = TestContext.Current.CancellationToken;
    var session = new ReaderSession();
    var service = new OverlappingReader(false);
    using var model = new RssFeedItemDetailViewModel(service, Article.Id, NewsFeedItemKind.Article, sessionStore: session);
    var writing = model.LoadAsync(token);
    model.Deactivate();
    if (newSession) session.Current = session.Current with { NativeSessionEpoch = 2 };
    var returning = model.EnsureViewerAsync(token);
    if (writeFirst)
    {
      service.CompleteWrite.SetException(new HttpRequestException());
      await writing;
    }
    service.CompleteFetch.SetResult(new(Article with { Title = "New article" }, null));
    await returning;
    if (!writeFirst)
    {
      service.CompleteWrite.SetException(new HttpRequestException());
      await writing;
    }
    Assert.Equal(!newSession, model.HasError);
    Assert.Equal("New article", model.UserContentTitle);
    Assert.False(model.Detail?.Item.IsRead);
    Assert.True(model.ReadActionEnabled);
    Assert.Equal([true], service.Writes);
  }

  [Theory]
  [InlineData(true, false, false)]
  [InlineData(false, false, false)]
  [InlineData(true, true, false)]
  [InlineData(false, true, false)]
  [InlineData(true, false, true)]
  [InlineData(false, false, true)]
  public async Task WriteFailsBeforeReturnAndOnlyTheOriginalReaderCanRetryAnUnappliedChange(
      bool target, bool newSession, bool serverApplied)
  {
    var token = TestContext.Current.CancellationToken;
    var session = new ReaderSession();
    var service = new OverlappingReader(!target);
    using var model = new RssFeedItemDetailViewModel(service, Article.Id, NewsFeedItemKind.Article, sessionStore: session);
    var writing = model.LoadAsync(token);
    if (!target)
    {
      await writing;
      writing = model.ChangeReadAsync(token);
    }
    model.Deactivate();
    service.CompleteWrite.SetException(new HttpRequestException());
    await writing;
    Assert.False(model.HasDetail);
    if (newSession) session.Current = session.Current with { NativeSessionEpoch = 2 };
    var fresh = Article with { IsRead = serverApplied ? target : !target, Title = "Updated" };
    service.CompleteFetch.SetResult(new(fresh, null));
    await model.EnsureViewerAsync(token);
    Assert.Equal(fresh.IsRead, model.Detail?.Item.IsRead);
    Assert.Equal("Updated", model.UserContentTitle);
    Assert.Equal([target], service.Writes);
    if (newSession || serverApplied)
    {
      Assert.False(model.HasError);
      return;
    }
    Assert.True(model.HasError);
    await model.RetryAsync(token);
    Assert.False(model.HasError);
    Assert.Equal(target, model.Detail?.Item.IsRead);
    Assert.Equal([target, target], service.Writes);
  }

  [Fact]
  public async Task RetryUsesTheFailedWriteWithoutReloadingOrApplyingItToAnotherReader()
  {
    var token = TestContext.Current.CancellationToken;
    var session = new ReaderSession();
    var service = new FocusedReader { Write = Task.FromException(new HttpRequestException()) };
    using var model = new RssFeedItemDetailViewModel(service, Article.Id, NewsFeedItemKind.Article, sessionStore: session);
    await model.LoadAsync(token);
    Assert.True(model.HasError);
    service.FailFetch = true;
    service.Write = Task.CompletedTask;
    await model.RetryAsync(token);
    Assert.True(model.Detail?.Item.IsRead);
    Assert.False(model.HasError);
    service.Write = Task.FromException(new HttpRequestException());
    await model.ChangeReadAsync(token);
    session.Current = new(new User("other", "other"));
    service.FailFetch = false;
    await model.RetryAsync(token);
    Assert.False(model.HasError);
    Assert.False(model.Detail?.Item.IsRead);
    Assert.Equal([("article", true), ("article", true), ("article", false)], service.Writes);
  }

  [Fact]
  public async Task FetchFailureStillRetriesTheFetch()
  {
    var service = new FocusedReader { FailFetch = true };
    using var model = new RssFeedItemDetailViewModel(service, Article.Id, NewsFeedItemKind.Article, sessionStore: new ReaderSession());
    await model.LoadAsync(TestContext.Current.CancellationToken);
    service.FailFetch = false;
    await model.RetryAsync(TestContext.Current.CancellationToken);
    Assert.True(model.Detail?.Item.IsRead);
    Assert.Single(service.Writes);
  }

  [Fact]
  public async Task SourceLaunchToleratesASaveButNeverReappliesAManuallyClearedMark()
  {
    var token = TestContext.Current.CancellationToken;
    var session = new ReaderSession();
    var service = new RecordingNewsFeedService([Article]);
    using var model = new NewsFeedsViewModel(service, NewsFeedScope.AllNews);
    await model.LoadAsync(token);
    var held = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var opening = model.OpenSourceAsync(model.Items[0], session, () => held.Task);
    await model.ToggleSaveAsync(model.Items[0], token);
    held.SetResult(true);
    await opening;
    Assert.True(model.Items[0].IsSaved);
    Assert.True(model.Items[0].IsRead);
    await model.ToggleReadAsync(model.Items[0], token);
    await model.OpenSourceAsync(model.Items[0], session, async () =>
    {
      await model.ToggleReadAsync(model.Items[0], token);
      await model.ToggleReadAsync(model.Items[0], token);
      return true;
    });
    Assert.False(model.Items[0].IsRead);
    Assert.Equal(4, service.ReadMutations.Count);
    Assert.Empty(model.PendingReadIds);
  }

  private sealed class OverlappingReader(bool initialRead) : IRssFeedItemDetailService, INewsReadService
  {
    private bool first = true;
    public List<bool> Writes { get; } = [];
    public TaskCompletionSource CompleteWrite { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<RssFeedItemDetail> CompleteFetch { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task<RssFeedItemDetail> FetchAsync(string itemId, NewsFeedItemKind kind, CancellationToken cancellationToken = default)
    {
      if (!first) return CompleteFetch.Task;
      first = false;
      return Task.FromResult(new RssFeedItemDetail(Article with { IsRead = initialRead }, null));
    }
    public Task SetReadAsync(string itemId, bool read, CancellationToken cancellationToken = default)
    {
      Writes.Add(read);
      return Writes.Count == 1 ? CompleteWrite.Task : Task.CompletedTask;
    }
  }
}
