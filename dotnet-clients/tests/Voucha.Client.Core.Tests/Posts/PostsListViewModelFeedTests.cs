using Voucha.Client.Core.Api;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed partial class PostsListViewModelFeedTests
{
  [Fact]
  public void SwitcherListsTheFeedsInOrder()
  {
    Assert.Equal(["any", "follow_users", "follow_communities", "follow_topics"], PostFeed.All.Select(feed => feed.FeedType));
    using var model = new PostsListViewModel(new ScriptedFeedService());
    Assert.Equal(["Following", "People", "Communities", "Topics"], model.FeedLabels);
  }

  [Theory]
  [InlineData("/feed", "any")]
  [InlineData("/feed/posts", "any")]
  [InlineData("/feed/posts/friends", "follow_users")]
  [InlineData("/feed/posts/communities", "follow_communities")]
  [InlineData("/feed/posts/topics", "follow_topics")]
  [InlineData(null, "any")]
  public void LinkPathSelectsItsFeed(string? path, string expected) =>
      Assert.Equal(expected, PostFeed.FromPath(path).FeedType);

  [Theory]
  [InlineData("any")]
  [InlineData("follow_users")]
  [InlineData("follow_communities")]
  [InlineData("follow_topics")]
  public async Task EachFeedRequestsItsOwnEndpoint(string feedType)
  {
    var service = new ScriptedFeedService(Page(["a"], "next"), Page(["b"]));
    using var model = new PostsListViewModel(service);

    await model.LoadFeedAsync(feedType, cancellationToken: TestContext.Current.CancellationToken);
    await model.LoadMoreAsync(TestContext.Current.CancellationToken);

    Assert.Equal(new[] { feedType, feedType }, service.Requests.Select(request => request.Feed));
    Assert.Equal(new string?[] { null, "next" }, service.Requests.Select(request => request.After));
    var endpoint = VouchaApiEndpoints.Posts(feedType, null, 20, null, null);
    Assert.Equal($"/api/v1/feeds/posts/{feedType}", endpoint.Path);
  }

  [Fact]
  public async Task EmptyPagesContinueWhileTheServerHasMore()
  {
    var service = new ScriptedFeedService(Page([], "one"), Page([], "two"), Page(["a"]));
    using var model = new PostsListViewModel(service);

    await model.LoadFeedAsync("follow_communities", cancellationToken: TestContext.Current.CancellationToken);

    Assert.Equal(new string?[] { null, "one", "two" }, service.Requests.Select(request => request.After));
    Assert.Equal(["a"], model.Items.Select(row => row.Id));
    Assert.False(model.ShowsEmptyState);
  }

  [Fact]
  public async Task EmptyPageRunStopsAtTheCapAndStaysContinuable()
  {
    var service = new ScriptedFeedService(
        Page([], "1"), Page([], "2"), Page([], "3"), Page([], "4"), Page([], "5"), Page([]));
    using var model = new PostsListViewModel(service);

    await model.LoadFeedAsync("follow_communities", cancellationToken: TestContext.Current.CancellationToken);

    Assert.Equal(5, service.Requests.Count);
    Assert.True(model.HasMore);
    Assert.False(model.CanAutomaticallyLoadMore);
    Assert.False(model.ShowsEmptyState);

    await model.LoadMoreAsync(TestContext.Current.CancellationToken);

    Assert.Equal("5", service.Requests[^1].After);
    Assert.True(model.ShowsEmptyState);
    Assert.True(model.IsCommunitiesFeed);
  }

  [Theory]
  [InlineData("one", "one")]
  [InlineData("one", "two", "one")]
  public async Task RepeatedCursorEndsTheList(params string[] cursors)
  {
    var service = new ScriptedFeedService(cursors.Select(cursor => Page([], cursor)).ToArray());
    using var model = new PostsListViewModel(service);

    await model.LoadFeedAsync(cancellationToken: TestContext.Current.CancellationToken);

    Assert.Equal(cursors.Length, service.Requests.Count);
    Assert.False(model.HasMore);
    Assert.True(model.ShowsEmptyState);
  }

  [Fact]
  public async Task SwitchingFeedsDropsRowsCursorAndError()
  {
    var held = Held();
    var service = new ScriptedFeedService(
        Page(["a"], "next"), Task.FromException<PostsFeedResponse>(new InvalidOperationException("offline")), held.Task);
    using var model = new PostsListViewModel(service);
    await model.LoadFeedAsync("follow_users", cancellationToken: TestContext.Current.CancellationToken);
    await model.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.True(model.HasError);

    var switching = model.LoadFeedAsync("follow_topics", cancellationToken: TestContext.Current.CancellationToken);

    Assert.Empty(model.Items);
    Assert.False(model.HasError);
    Assert.Null(service.Requests[^1].After);
    held.SetResult(Result([]));
    await switching;
    Assert.True(model.ShowsEmptyState);
  }

  [Fact]
  public async Task LateResponseFromTheEarlierFeedIsIgnored()
  {
    var late = Held();
    var service = new ScriptedFeedService(late.Task, Page(["new"]));
    using var model = new PostsListViewModel(service);
    var earlier = model.LoadFeedAsync("follow_users", cancellationToken: TestContext.Current.CancellationToken);

    await model.LoadFeedAsync("follow_topics", cancellationToken: TestContext.Current.CancellationToken);
    late.SetResult(Result(["old"], "old-next"));
    await earlier;

    Assert.Equal(["new"], model.Items.Select(row => row.Id));
    Assert.False(model.HasMore);
    Assert.Equal(2, service.Requests.Count);
  }

  [Fact]
  public async Task AccountChangeDropsTheListAndItsInFlightPage()
  {
    var late = Held();
    var service = new ScriptedFeedService(Page(["a"], "next"), late.Task);
    using var model = new PostsListViewModel(service);
    model.UseAccount("one");
    await model.LoadFeedAsync(cancellationToken: TestContext.Current.CancellationToken);
    var paging = model.LoadMoreAsync(TestContext.Current.CancellationToken);

    model.UseAccount("two");

    Assert.Empty(model.Items);
    Assert.False(model.HasMore);
    Assert.Equal(LoadState.Idle, model.State);
    late.SetResult(Result(["b"], "later"));
    await paging;
    Assert.Empty(model.Items);
  }

  [Fact]
  public async Task SameAccountKeepsItsRows()
  {
    using var model = new PostsListViewModel(new ScriptedFeedService(Page(["a"])));
    model.UseAccount("one");
    await model.LoadFeedAsync(cancellationToken: TestContext.Current.CancellationToken);

    model.UseAccount("one");

    Assert.Single(model.Items);
  }
}
