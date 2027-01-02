using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Profiles;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Profiles;

public sealed partial class ProfileViewModelSafetyTests
{
  private static NativeUserProfileScope SharesScope => new(NativeUserProfileSection.Shares, NativeUserProfileCollectionKind.Shares);
  private static User ShareOwner => new("owner", "alice");
  private static Guid DistributionId => Guid.Parse("01900000-0000-7000-8000-000000000111");

  [Theory]
  [InlineData(false, "another", false)]
  [InlineData(true, "owner", false)]
  [InlineData(true, "another", true)]
  public async Task RejectedShareCardsRequireStaffViewingAnotherAuthor(bool staff, string author, bool visible)
  {
    using var model = NewViewModel(ShareOwner);
    using var handler = new ShareHandler();
    using var http = ConfigureShared(model, handler, new ShareSession());
    model.SetCurrentViewer("owner", "alice", isStaffViewer: staff);
    var share = Share() with { EntityType = "post", PostType = "discussion" };
    var id = share.EntityId!.Value.ToString("D");
    var page = new ProfileSharesResponse("everyone", [share], new(null, false, null))
    {
      Posts = new Dictionary<string, Post>
      {
        [id] = new(id, "discussion", "Review", "Review text", author, ClearanceStatus: "rejected"),
      },
    };
    handler.Pages.Enqueue(Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(page) }));
    await model.LoadPublicScopeAsync("alice", SharesScope, TestContext.Current.CancellationToken);
    var row = Assert.Single(model.ShareItems);
    Assert.Equal(visible, row.Card is not null);
    if (!visible) return;
    Assert.Equal("Review text", row.Card!.Summary);
    model.SetCurrentViewer("owner", "alice", isStaffViewer: false);
    Assert.Empty(model.ShareItems);
  }

  [Fact]
  public void SharesDecodePageSourcesAndViewerVoteAndMetrics()
  {
    var detail = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.comments.post-detail.capped-metrics"))!;
    var list = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.list-items.default"))!;
    const string id = "70000000-0000-7000-8000-000000005400";
    var page = new JsonObject
    {
      ["shares_visibility"] = "everyone",
      ["page_info"] = new JsonObject { ["has_next_page"] = false },
      ["results"] = new JsonArray(),
      ["posts"] = new JsonObject { [id] = detail["post"]!.DeepClone() },
      ["rss_feed_items"] = list["rss_feed_items"]!.DeepClone(),
      ["posts_metrics"] = new JsonObject { [id] = detail["post_metrics"]!.DeepClone() },
      ["election_votes"] = new JsonObject { [id] = detail["election_vote"]!.DeepClone() },
    };

    var response = page.Deserialize<ProfileSharesResponse>(VouchaApiJson.Options)!;

    Assert.Equal("Comment thread fixture", response.Posts![id].Title);
    Assert.Equal("Saved article", response.RssFeedItems!["item-1"].Data?.Title);
    Assert.Equal(1000, response.PostsMetrics![id].Count.Descendants);
    Assert.True(response.PostsMetrics[id].CountCapped.Descendants);
    Assert.Equal(ElectionVoteChoice.Like, response.ElectionVotes![id].Choice);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task HiddenSharedRouteDoesNotFetchEvenWhenAskedDirectly(bool omittedKey)
  {
    var visible = new Dictionary<string, bool>();
    if (!omittedKey) visible["shares"] = false;
    using var model = NewViewModel(ShareOwner, metrics: new(null, "owner", new(), ListsVisible: visible));
    using var handler = new ShareHandler();
    using var http = ConfigureShared(model, handler, new ShareSession());
    await model.LoadPublicScopeAsync("alice", SharesScope, TestContext.Current.CancellationToken);
    await model.SelectScopeAsync(NativeUserProfileCollectionKind.Shares, TestContext.Current.CancellationToken);
    Assert.True(model.IsOverviewScope);
    Assert.DoesNotContain(model.PrimaryTabs, row => row.Section == NativeUserProfileSection.Shares && row.IsVisible);
    Assert.Empty(handler.Calls);
  }

  [Fact]
  public async Task PublicRssUsesCanonicalIdAndPageAudienceAndKeepsEmptyCursor()
  {
    using var model = NewViewModel(ShareOwner, metrics: new(null, "owner", new(), ListsVisible: new Dictionary<string, bool> { ["shares"] = true }));
    using var handler = new ShareHandler();
    handler.Pages.Enqueue(Page("everyone", "a +&/", []));
    handler.Pages.Enqueue(Page("followers", null, [Share()]));
    using var http = ConfigureShared(model, handler, new ShareSession { Current = SessionSnapshot.Anonymous });
    var token = TestContext.Current.CancellationToken;
    await model.LoadPublicScopeAsync("alice", SharesScope, token);
    Assert.True(model.CanLoadMore);
    Assert.False(model.ShowEmptyShares);
    Assert.Equal(new Uri("https://voucha.ai/rss/users/owner/shared"), model.SharedFeed);
    await model.LoadMoreAsync(token);
    Assert.Null(model.SharedFeed);
    Assert.False(model.CanLoadMore);
    var row = Assert.Single(model.ShareItems);
    Assert.False(row.CanDelete);
    await model.DeleteShareAsync(row, token);
    Assert.Equal(["GET /api/v1/users/owner/shares?limit=25", "GET /api/v1/users/owner/shares?after=a%20%2B%26%2F&limit=25"], handler.Calls);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task OnlyOwnerSeesUnavailableRowAndCanContinueAfterRemovingIt(bool owner)
  {
    using var model = NewViewModel(ShareOwner, metrics: new(null, "owner", new(), ListsVisible: new Dictionary<string, bool> { ["shares"] = true }));
    using var handler = new ShareHandler();
    handler.Pages.Enqueue(Page("everyone", "next", [Share() with { Unavailable = true }]));
    if (owner) handler.Pages.Enqueue(Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent)));
    handler.Pages.Enqueue(Page("everyone", null, [Share()]));
    var session = new ShareSession();
    if (!owner) session.Current = SessionSnapshot.Anonymous;
    using var http = ConfigureShared(model, handler, session);
    var token = TestContext.Current.CancellationToken;
    await model.LoadPublicScopeAsync("alice", SharesScope, token);
    if (owner)
    {
      var row = Assert.Single(model.ShareItems);
      Assert.True(row.ShowRemove);
      Assert.False(row.CanOpen);
      Assert.Empty(row.Title);
      await model.DeleteShareAsync(row, token);
      Assert.Equal($"DELETE /api/v1/shares/{DistributionId:D}", handler.Calls.Last());
    }
    Assert.Empty(model.ShareItems);
    Assert.False(model.ShowEmptyShares);
    Assert.True(model.CanLoadMore);
    await model.LoadMoreAsync(token);
    Assert.True(Assert.Single(model.ShareItems).CanOpen);
    Assert.Contains("after=next", handler.Calls.Last(), StringComparison.Ordinal);
  }

  [Fact]
  public async Task OwnerDeletesByDistributionIdAndOnlyOnceAcrossOverlappingPages()
  {
    using var model = NewViewModel(ShareOwner);
    using var handler = new ShareHandler();
    handler.Pages.Enqueue(Page("followers", "opaque", [Share()]));
    handler.Pages.Enqueue(Page("followers", null, [Share() with { Note = null }]));
    var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
    handler.Pages.Enqueue(held.Task);
    using var http = ConfigureShared(model, handler, new ShareSession());
    var token = TestContext.Current.CancellationToken;
    await model.LoadPublicScopeAsync("alice", SharesScope, token);
    Assert.Contains(model.PrimaryTabs, row => row.Label == "Shared" && row.IsVisible);
    await model.LoadMoreAsync(token);
    var row = Assert.Single(model.ShareItems);
    Assert.False(row.HasNote);
    var delete = model.DeleteShareAsync(row, token);
    Assert.False(model.CanChangeShares);
    await model.DeleteShareAsync(row, token);
    Assert.Equal(3, handler.Calls.Count);
    Assert.Equal($"DELETE /api/v1/shares/{DistributionId:D}", handler.Calls.Last());
    held.SetResult(new HttpResponseMessage(HttpStatusCode.NoContent));
    await delete;
    Assert.True(model.ShowEmptyShares);
    Assert.Empty(model.ShareItems);
    await model.DeleteShareAsync(row, token);
    Assert.Equal(3, handler.Calls.Count);
  }

  [Fact]
  public async Task AlreadyRemovedShareKeepsOtherRowsFeedAndContinuation()
  {
    using var model = NewViewModel(ShareOwner);
    using var handler = new ShareHandler();
    var other = Share() with { Id = Guid.Parse("01900000-0000-7000-8000-000000000113") };
    handler.Pages.Enqueue(Page("everyone", "opaque", [Share(), other]));
    handler.Pages.Enqueue(Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
    handler.Pages.Enqueue(Page("everyone", null, []));
    using var http = ConfigureShared(model, handler, new ShareSession());
    var token = TestContext.Current.CancellationToken;
    await model.LoadPublicScopeAsync("alice", SharesScope, token);
    await model.DeleteShareAsync(model.ShareItems.First(row => row.Share.Id == DistributionId), token);
    Assert.Null(model.CollectionErrorMessage);
    Assert.Equal(other.Id, Assert.Single(model.ShareItems).Share.Id);
    Assert.Equal(new Uri("https://voucha.ai/rss/users/owner/shared"), model.SharedFeed);
    Assert.True(model.CanLoadMore);
    await model.LoadMoreAsync(token);
    Assert.Equal("GET /api/v1/users/owner/shares?after=opaque&limit=25", handler.Calls.Last());
  }

  [Fact]
  public async Task LosingPermissionClearsRowsAndRssWhileTransientFailurePreservesCursor()
  {
    using var model = NewViewModel(ShareOwner);
    using var handler = new ShareHandler();
    handler.Pages.Enqueue(Page("everyone", "opaque", [Share()]));
    handler.Pages.Enqueue(Task.FromException<HttpResponseMessage>(new HttpRequestException("unsafe")));
    handler.Pages.Enqueue(Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)));
    using var http = ConfigureShared(model, handler, new ShareSession());
    var token = TestContext.Current.CancellationToken;
    await model.LoadPublicScopeAsync("alice", SharesScope, token);
    await model.LoadMoreAsync(token);
    Assert.Single(model.ShareItems);
    Assert.Equal("Action failed", model.CollectionErrorMessage);
    Assert.True(model.CanLoadMore);
    await model.LoadMoreAsync(token);
    Assert.Empty(model.ShareItems);
    Assert.False(model.ShowSharedFeed);
    Assert.False(model.CanLoadMore);
  }

  [Fact]
  public async Task StalePageCannotReappearAndStaleOwnerCannotWithdraw()
  {
    using var model = NewViewModel(ShareOwner);
    using var handler = new ShareHandler();
    handler.Pages.Enqueue(Page("everyone", "opaque", [Share()]));
    var held = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
    handler.Pages.Enqueue(held.Task);
    var session = new ShareSession();
    using var http = ConfigureShared(model, handler, session);
    var token = TestContext.Current.CancellationToken;
    await model.LoadPublicScopeAsync("alice", SharesScope, token);
    var row = Assert.Single(model.ShareItems);
    var next = model.LoadMoreAsync(token);
    session.Current = SessionSnapshot.Anonymous;
    model.SetCurrentViewer(null, null);
    held.SetResult(await Page("everyone", null, [Share()]));
    await next;
    Assert.False(model.ShowSharedFeed);
    Assert.Empty(model.ShareItems);
    await model.DeleteShareAsync(row, token);
    Assert.Equal(2, handler.Calls.Count);
  }

  [Fact]
  public async Task NewSessionForSameOwnerInvalidatesPreviousShares()
  {
    using var model = NewViewModel(ShareOwner);
    using var handler = new ShareHandler();
    handler.Pages.Enqueue(Page("everyone", null, [Share()]));
    var session = new ShareSession();
    using var http = ConfigureShared(model, handler, session);
    var token = TestContext.Current.CancellationToken;
    await model.LoadPublicScopeAsync("alice", SharesScope, token);
    var row = Assert.Single(model.ShareItems);
    session.Current = session.Current with { NativeSessionEpoch = 2 };
    model.SetCurrentViewer("owner", "alice");
    Assert.Empty(model.ShareItems);
    Assert.False(model.ShowSharedFeed);
    await model.DeleteShareAsync(row, token);
    Assert.Single(handler.Calls);
  }

  private static ProfileShare Share() => new(DistributionId, DateTimeOffset.UnixEpoch, "A note",
      Guid.Parse("01900000-0000-7000-8000-000000000112"), "rss_feed_item", "Article", "/news");

  private static Task<HttpResponseMessage> Page(string audience, string? cursor, IReadOnlyList<ProfileShare> items) =>
      Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = JsonContent.Create(new ProfileSharesResponse(audience, items, new(cursor, cursor is not null, null))),
      });

  private static HttpClient ConfigureShared(ProfileViewModel model, ShareHandler handler, ShareSession session)
  {
    var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://api.example.test") };
    model.SetCurrentViewer(session.Current.Identity?.Id, session.Current.Identity?.Username);
    model.ConfigureShares(new VouchaApiClient(http), session);
    return http;
  }

  private sealed class ShareHandler : HttpMessageHandler
  {
    public Queue<Task<HttpResponseMessage>> Pages { get; } = [];
    public List<string> Calls { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Calls.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
      return Pages.Dequeue();
    }
  }

  private sealed class ShareSession : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; set; } = new(ShareOwner);
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
