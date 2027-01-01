using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.NewsFeeds;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed partial class NewsFeedsViewModelTests
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task StartupIdentityReloadsArticleBeforeOrAfterAnonymousFetchCompletes(bool completesFirst)
  {
    var token = TestContext.Current.CancellationToken;
    var reader = new StartupReader();
    var session = new ReaderSession { Current = SessionSnapshot.Anonymous };
    using var detail = new RssFeedItemDetailViewModel(reader, Article.Id, NewsFeedItemKind.Article, sessionStore: session);
    var loading = detail.EnsureViewerAsync(token);
    if (completesFirst)
    {
      reader.Release();
      await loading;
      Assert.False(detail.CanChangeRead);
    }
    session.Current = new(new User("member", "member"));
    await detail.EnsureViewerAsync(token);
    if (!completesFirst) reader.Release();
    await loading;
    Assert.True(detail.ReadActionEnabled);
    Assert.True(detail.Detail?.Item.IsRead);
    Assert.Equal("Story", detail.UserContentTitle);
    Assert.Equal(1, reader.Marks);
    await detail.EnsureViewerAsync(token);
    Assert.Equal(2, reader.Fetches);
  }

  [Fact]
  public async Task DifferentAccountDuringLoadRefreshesArticleWithoutTransferringTheOpenAction()
  {
    var token = TestContext.Current.CancellationToken;
    var reader = new StartupReader();
    var session = new ReaderSession();
    using var detail = new RssFeedItemDetailViewModel(reader, Article.Id, NewsFeedItemKind.Article, sessionStore: session);
    var loading = detail.EnsureViewerAsync(token);
    session.Current = new(new User("other", "other"));
    await detail.EnsureViewerAsync(token);
    reader.Release();
    await loading;
    Assert.True(detail.CanChangeRead);
    Assert.False(detail.Detail?.Item.IsRead);
    Assert.Equal("Story", detail.UserContentTitle);
    Assert.Equal(0, reader.Marks);
    session.Current = SessionSnapshot.Anonymous;
    await detail.EnsureViewerAsync(token);
    Assert.False(detail.CanChangeRead);
    Assert.True(detail.HasDetail);
  }

  private sealed class StartupReader : IRssFeedItemDetailService, INewsReadService
  {
    private readonly TaskCompletionSource<RssFeedItemDetail> first = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Fetches { get; private set; }
    public int Marks { get; private set; }
    public void Release() => first.SetResult(new(Article with { Title = "Obsolete" }, null));

    public Task<RssFeedItemDetail> FetchAsync(string itemId, NewsFeedItemKind kind, CancellationToken cancellationToken = default)
      => ++Fetches == 1 ? first.Task : Task.FromResult(new RssFeedItemDetail(Article, null));

    public Task SetReadAsync(string itemId, bool read, CancellationToken cancellationToken = default)
    {
      Marks++;
      return Task.CompletedTask;
    }
  }
}
