using System.Net;
using System.Text;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Posts;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed class PostsListViewModelSharerTests
{
  [Fact]
  public void FeedResultDecodesTheSharer()
  {
    var response = JsonSerializer.Deserialize<PostsFeedResponse>(
        Page("post-1", "account-named", hasMore: false), VouchaApiJson.Options)!;

    Assert.Equal("account-named", Assert.Single(response.Results).SharedById);
  }

  [Fact]
  public async Task LegacyDeliveryKeepsBylineWithoutShowingTheNote()
  {
    using var handler = new QueueHandler(Page("post", "account-named", false, deliveryType: null));
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    using var model = new PostsListViewModel(new ApiPostsService(new VouchaApiClient(http)));
    await model.LoadFeedAsync(cancellationToken: TestContext.Current.CancellationToken);
    var row = Assert.Single(model.Items);
    Assert.Equal("Shared by sharer", row.Subtitle);
    Assert.Null(row.ShareNote);
    Assert.Null(row.ReportTarget);
  }

  [Theory]
  [InlineData("account-named", "Shared by sharer")]
  [InlineData("account-unnamed", "Review by author")]
  [InlineData("account-missing", "Review by author")]
  [InlineData(null, "Review by author")]
  public async Task FirstAndLaterPagesNameTheSharerAndNeverShowAnAccountId(string? sharerId, string subtitle)
  {
    using var handler = new QueueHandler(
        Page("post-1", sharerId, hasMore: true), Page("post-2", sharerId, hasMore: false));
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    using var viewModel = new PostsListViewModel(new ApiPostsService(new VouchaApiClient(http)));

    await viewModel.LoadFeedAsync(cancellationToken: TestContext.Current.CancellationToken);
    await viewModel.LoadMoreAsync(TestContext.Current.CancellationToken);

    Assert.Equal(["post-1", "post-2"], viewModel.Items.Select(row => row.Id));
    Assert.All(viewModel.Items, row =>
    {
      Assert.Equal(subtitle, row.Subtitle);
      Assert.Equal(sharerId == "account-named", row.HasShareNote);
      Assert.Equal(sharerId == "account-named" ? "<b>literal</b>" : null, row.ShareNote);
    });
  }

  [Fact]
  public async Task PaginationAndVoteRollbackPreserveEachDeliveryOfOnePost()
  {
    using var handler = new QueueHandler(
        Page("post", "account-named", true, "direct", "direct"),
        Page("post", "account-named", true, "first"),
        Page("post", "second", false, "second", note: "Second note"));
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    using var model = new PostsListViewModel(new ApiPostsService(new VouchaApiClient(http)));
    var token = TestContext.Current.CancellationToken;
    await model.LoadFeedAsync(cancellationToken: token);
    await model.LoadMoreAsync(token);
    await model.LoadMoreAsync(token);
    Assert.Equal([null, "<b>literal</b>", "Second note"], model.Items.Select(row => row.ShareNote));

    await model.VotePostAsync(model.Items[1], ElectionVoteChoice.Like, token);
    Assert.NotNull(model.ErrorMessage);
    Assert.Equal([null, "first", "second"], model.Items.Select(row => row.ReportTarget?.DeliveryId));
    Assert.Equal([null, "account-named", "second"], model.Items.Select(row => row.ReportTarget?.SenderId));
    Assert.All(model.Items, row => Assert.Equal(1, row.VoteCountUp));
    Assert.Equal(["Review by author", "Shared by sharer", "Shared by another"], model.Items.Select(row => row.Subtitle));
    Assert.Equal([null, "<b>literal</b>", "Second note"], model.Items.Select(row => row.ShareNote));
  }

  [Fact]
  public async Task NewDeliveryKeepsInteractionsChangedWhileItsPageWasInFlight()
  {
    using var handler = new DelayedSharePage();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    using var model = new PostsListViewModel(new ApiPostsService(new VouchaApiClient(http)));
    var token = TestContext.Current.CancellationToken;
    await model.LoadFeedAsync(cancellationToken: token);
    var loading = model.LoadMoreAsync(token);
    await handler.Started.Task.WaitAsync(token);
    await model.VotePostAsync(model.Items[0], ElectionVoteChoice.Like, token);
    await model.ToggleSaveAsync(model.Items[0], token);
    await model.ToggleHideAsync(model.Items[0], token);
    handler.Release.SetResult();
    await loading;

    Assert.Equal(["Shared by sharer", "Shared by another"], model.Items.Select(row => row.Subtitle));
    Assert.Equal(["Original", "New delivery"], model.Items.Select(row => row.ShareNote));
    Assert.All(model.Items, row =>
    {
      Assert.Equal("Updated post", row.Title);
      Assert.Equal(ElectionVoteChoice.Like, row.CurrentVoteChoice);
      Assert.Equal(2, row.VoteCountUp);
      Assert.Equal(0, row.VoteCountDown);
      Assert.Equal(1, row.VoteScoreNet);
      Assert.True(row.IsSaved);
      Assert.True(row.IsHidden);
    });
  }

  private sealed class DelayedSharePage : HttpMessageHandler
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method != HttpMethod.Get) return new(HttpStatusCode.NoContent);
      var next = request.RequestUri!.Query.Contains("after=", StringComparison.Ordinal);
      if (next)
      {
        Started.SetResult();
        await Release.Task.WaitAsync(cancellationToken);
      }
      var body = next
          ? Page("post", "second", false, "second", note: "New delivery")
          : Page("post", "account-named", true, "first", note: "Original");
      return new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
  }

  private static string Page(string postId, string? sharerId, bool hasMore, string? deliveryId = null,
      string? deliveryType = "share", string note = "<b>literal</b>") => JsonSerializer.Serialize(new
      {
        results = new[] { new { id = deliveryId ?? postId, entity_id = postId, shared_by_id = sharerId, delivery_type = deliveryType, note } },
        page_info = new { has_next_page = hasMore, end_cursor = hasMore ? deliveryId ?? "next" : null, start_cursor = (string?)null },
        posts = new Dictionary<string, object>
        {
          [postId] = new
          {
            id = postId,
            post_type = "review",
            title = hasMore ? "Shared post" : "Updated post",
            markdown = "Body",
            created_by_id = "account-author",
            created_by = new { id = "account-author", username = "author" },
          },
        },
        post_elections = new Dictionary<string, object> { [postId] = new { id = postId, votes_count_up = 1, votes_score_net = hasMore ? 1 : 0 } },
        users = new Dictionary<string, object>
        {
          ["second"] = new { id = "second", username = "another" },
          ["account-named"] = new { id = "account-named", username = "sharer" },
          ["account-unnamed"] = new { id = "account-unnamed", username = (string?)null },
        },
        communities = new Dictionary<string, object>(),
      });

  private sealed class QueueHandler(params string[] bodies) : HttpMessageHandler
  {
    private readonly Queue<string> bodies = new(bodies);

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(bodies.Count == 0 ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
        {
          Content = new StringContent(bodies.Count == 0 ? "{}" : bodies.Dequeue(), Encoding.UTF8, "application/json"),
        });
  }
}
