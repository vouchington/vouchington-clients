using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.NewsFeeds;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed partial class NewsFeedsViewModelTests
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task FailedExitBatchFollowsOnlyOriginalReaderUntilRetry(bool changeViewer)
  {
    using var handler = new ReadBatchHandler { RejectBatch = true };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new ReaderSession { Current = new(new User("viewer", "viewer")) { NativeSessionEpoch = 4 } };
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new(http)), NewsFeedScope.AllNews) { InlineReading = true };
    model.UseViewer("viewer");
    model.BeginReading(session);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.True(model.QueueInlineRead(model.Items[0]));
    Assert.True(model.QueueInlineRead(model.Items[3]));
    await model.FlushInlineReadsAsync();
    Assert.Equal(["a", "a", "c"], model.Items.Where(row => row.ReadStatus.SaveFailed).Select(row => row.Id));
    model.OnUiLocaleChanged();
    Assert.Equal(["a", "a", "c"], model.Items.Where(row => row.ReadStatus.SaveFailed).Select(row => row.Id));
    if (changeViewer) session.Current = session.Current with { NativeSessionEpoch = 5 };
    model.ReopenReader(session);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.Equal(!changeViewer, model.Items[0].ReadStatus.SaveFailed);
    if (changeViewer) return;
    handler.RejectBatch = false;
    Assert.True(model.QueueInlineRead(model.Items[0]));
    await model.FlushInlineReadsAsync();
    Assert.Equal(["c"], model.Items.Where(row => row.ReadStatus.SaveFailed).Select(row => row.Id));
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public async Task MarkUnreadHonorsOriginalModeAndDoesNotSuppressANewReader(bool inline, bool refused)
  {
    using var handler = new ReadBatchHandler { HoldUndo = true, RejectUndo = refused };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new ReaderSession { Current = new(new User("viewer", "viewer")) { NativeSessionEpoch = 4 } };
    using var model = new NewsFeedsViewModel(new ApiNewsFeedService(new(http)), NewsFeedScope.AllNews) { InlineReading = inline };
    var token = TestContext.Current.CancellationToken;
    model.UseViewer("viewer");
    model.BeginReading(session);
    await model.LoadAsync(token);
    var article = model.Items[0];
    article.ReadStatus.Confirm(true);
    model.Items[1].ReadStatus.Confirm(true);
    var saving = model.ToggleReadForViewerAsync(article, session.Current, token);
    try
    {
      await handler.Started.Task.WaitAsync(token);
      Assert.Equal(inline, article.IsRead);
      Assert.Equal(inline, model.Items[1].IsRead);
      model.InlineReading = true;
      model.ReopenReader(session);
    }
    finally
    {
      handler.Release.TrySetResult();
      await saving;
    }
    Assert.Equal(refused, article.IsRead);
    Assert.Equal(refused, model.Items[1].IsRead);
    Assert.Equal(refused, model.HasError);
    Assert.Equal(!refused, model.QueueInlineRead(article));
    await model.FlushInlineReadsAsync();
  }
}
