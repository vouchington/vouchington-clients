using Voucha.Client.Core.NewsFeeds;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed partial class NewsFeedsViewModelTests
{
  [Theory]
  [InlineData(NewsFeedScope.YourFeed, "feed_news")]
  [InlineData(NewsFeedScope.AllNews, "news")]
  [InlineData(NewsFeedScope.AllVideos, "news")]
  [InlineData(NewsFeedScope.YourPodcasts, "feed_news")]
  [InlineData(NewsFeedScope.YourSources, "sources")]
  [InlineData(NewsFeedScope.AllSources, "sources")]
  public async Task ReportsOnlyTheDisplayedFeedScope(NewsFeedScope scope, string list)
  {
    using var model = new NewsFeedsViewModel(new SampleNewsFeedService(), scope.GetKind());
    var token = TestContext.Current.CancellationToken;
    await model.LoadAsync(token);
    await model.SelectScopeAsync(scope, token);
    Assert.Equal(list, model.DisplayedList?.List.Kind);
    Assert.Null(model.DisplayedList?.List.Id);
  }
}
