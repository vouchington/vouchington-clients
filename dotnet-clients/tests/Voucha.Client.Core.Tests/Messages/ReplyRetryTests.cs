using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Messages;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Messages;

public sealed class ReplyRetryTests
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task LostResponseAndManualResendLeaveOneDirectMessage(bool firstMessage)
  {
    var token = TestContext.Current.CancellationToken;
    using var handler = new ReplyHandler(timeout: firstMessage);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new DirectMessagesViewModel(new ApiDirectMessagesService(new VouchaApiClient(http)), "me");
    if (firstMessage)
    {
      Assert.False(await model.CreateConversationAsync(["other"], " Hello ", cancellationToken: token));
    }
    else
    {
      await model.SelectConversationAsync("thread", token);
      Assert.False(await model.SendMessageAsync(" Hello ", token));
    }

    await model.SelectConversationAsync("thread", token);
    Assert.All(handler.MessageQueries, query => Assert.DoesNotContain("consistency", query));
    Assert.Single(model.Messages);
    Assert.True(await model.SendMessageAsync("Hello", token));
    Assert.Single(model.Messages);
    Assert.Contains("consistency=primary", handler.MessageQueries.Last());
    Assert.Single(handler.Committed);
    Assert.Equal(2, handler.Attempts);

    Assert.True(await model.SendMessageAsync("Hello", token));
    Assert.Equal(2, model.Messages.Count);
    Assert.Equal(2, handler.Committed.Count);
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public async Task LostModmailReplyResponseIsReplayedOnRoutedThread(bool lateReload, bool failReload)
  {
    var token = TestContext.Current.CancellationToken;
    using var handler = new ReplyHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)));
    await model.LoadModmailThreadSurfaceAsync("builders", "thread", token);

    Assert.False(await model.SendRoutedModmailMessageAsync("thread", "Hello", "thread", token));
    handler.PendingReply = new(TaskCreationOptions.RunContinuationsAsynchronously);
    var retry = model.SendRoutedModmailMessageAsync("thread", "Hello", "thread", token);
    Assert.Equal(2, handler.Attempts);
    handler.FailReload = failReload;
    handler.HoldReload = lateReload;
    var reload = model.LoadModmailThreadSurfaceAsync("builders", "thread", token);
    if (lateReload) Assert.False(reload.IsCompleted);
    else await reload;
    handler.PendingReply.SetResult();
    Assert.True(await retry);
    handler.ReleasePage.SetResult();
    await reload;
    Assert.Collection(handler.MessageQueries,
        query => Assert.DoesNotContain("consistency", query),
        query => Assert.DoesNotContain("consistency", query),
        query => Assert.Contains("consistency=primary", query));
    Assert.NotNull(model.ModmailThreadHeader);
    Assert.Single(model.Moderation);
    Assert.Single(handler.Committed);
    Assert.Equal(2, handler.Attempts);

    Assert.True(await model.SendRoutedModmailMessageAsync("thread", "Hello", "thread", token));
    Assert.Equal(2, handler.Committed.Count);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ModmailHeaderCannotCrossAnInboxNavigationOrReplacementSession(bool openInbox)
  {
    var token = TestContext.Current.CancellationToken;
    var store = new DeletionSessionStore();
    store.Change("member", 1);
    using var handler = new ReplyHandler { HoldHeader = true };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), store);
    var headerRequestDeadline = TimeSpan.FromSeconds(5);
    var requested = handler.HeaderRequested.Task.WaitAsync(headerRequestDeadline, token);
    var load = model.LoadModmailThreadSurfaceAsync("builders", "thread", token);
    try
    {
      try
      {
        await requested;
      }
      catch (TimeoutException)
      {
        Assert.Fail("Missing modmail header request.");
      }
      if (openInbox)
      {
        await model.LoadSurfaceAsync("builders", CommunityDetailSurfaceSection.Modmail, token);
        Assert.Single(handler.InboxQueries);
      }
      else store.Change("member", 2);
    }
    finally
    {
      handler.ReleasePage.SetResult();
    }
    await load;
    Assert.Null(model.ModmailThreadHeader);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task RefreshedInboxDiscardsAnOlderReadAndUsesTheReplacementCursor(bool firstPage)
  {
    var token = TestContext.Current.CancellationToken;
    using var handler = new ReplyHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)));
    await model.LoadSurfaceAsync("builders", CommunityDetailSurfaceSection.Modmail, token);
    handler.HoldReload = firstPage;
    var earlier = firstPage ? model.LoadSelectedSectionAsync(token) : model.LoadMoreCommunityListAsync(token);
    handler.HoldReload = false;
    Assert.False(earlier.IsCompleted);

    Assert.False(await model.SendModmailMessageAsync("thread", "Hello", token));
    Assert.True(await model.SendModmailMessageAsync("thread", "Hello", token));
    handler.ReleasePage.SetResult();
    await earlier;
    Assert.True(model.CanLoadMoreCommunityList);
    await model.LoadMoreCommunityListAsync(token);
    Assert.Collection(handler.InboxQueries,
        query => Assert.DoesNotContain("after=", query),
        query => Assert.Equal(!firstPage, query.Contains("after=previous", StringComparison.Ordinal)),
        query => Assert.DoesNotContain("after=", query),
        query => Assert.Contains("after=latest", query));
  }

  private sealed class ReplyHandler(bool timeout = false) : HttpMessageHandler
  {
    private const string Conversation = """
        {"conversation":{"id":"thread","channel_type":"direct","title":"Thread","created_at":"2026-07-01T10:00:00Z","updated_at":"2026-07-01T10:00:00Z"}}
        """;
    public Dictionary<Guid, string> Committed { get; } = [];
    public List<string> MessageQueries { get; } = [];
    public bool HoldHeader { get; init; }
    public TaskCompletionSource HeaderRequested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool FailReload { get; set; }
    public bool HoldReload { get; set; }
    public TaskCompletionSource? PendingReply { get; set; }
    public TaskCompletionSource ReleasePage { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public List<string> InboxQueries { get; } = [];
    public int Attempts { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var path = request.RequestUri!.AbsolutePath;
      if (path == "/api/v1/communities/builders/modmail/thread" && HoldHeader)
        return DelayedHeaderAsync(cancellationToken);
      if (path == "/api/v1/communities/builders/modmail")
      {
        var query = request.RequestUri.Query;
        InboxQueries.Add(query);
        if (HoldReload || query.Contains("after=previous", StringComparison.Ordinal))
          return PreviousPageAsync(cancellationToken);
        if (query.Contains("after=latest", StringComparison.Ordinal)) return Respond(Page([]));
        var cursor = Attempts == 0 ? "previous" : "latest";
        return Respond($$$"""{"results":[],"page_info":{"has_next_page":true,"end_cursor":"{{{cursor}}}"}}""");
      }
      if (request.Method == HttpMethod.Get &&
          path is "/api/v1/my/messages/thread/messages" or "/api/v1/communities/builders/modmail/thread/messages")
      {
        MessageQueries.Add(request.RequestUri.Query);
        if (HoldReload && !request.RequestUri.Query.Contains("consistency", StringComparison.Ordinal))
          return PreviousPageAsync(cancellationToken);
      }
      if (request.Method == HttpMethod.Post && path.EndsWith("/messages", StringComparison.Ordinal) &&
          path != "/api/v1/my/messages")
      {
        var key = Guid.Parse(Assert.Single(request.Headers.GetValues("Idempotency-Key")));
        Committed.TryAdd(key, $$"""
            {"id":"{{key}}","conversation_id":"thread","body_text":"Hello","created_by_id":"me","sender_username":"me","created_at":"2026-07-01T00:00:00Z"}
            """);
        if (++Attempts == 1)
        {
          if (timeout) throw new TaskCanceledException("Timeout after commit");
          throw new HttpRequestException("Response lost after commit");
        }
        return ConfirmReplyAsync(key, cancellationToken);
      }

      return Respond(path switch
      {
        "/api/v1/my/messages" when request.Method == HttpMethod.Post => Conversation,
        "/api/v1/my/messages/thread" => Conversation,
        "/api/v1/my/messages" or "/api/v1/my/messages/thread/participants" => Page([]),
        "/api/v1/my/messages/thread/messages" or "/api/v1/communities/builders/modmail/thread/messages" => Page(Committed.Values),
        "/api/v1/communities/builders/modmail/thread" => ApiFixtureLoader.LoadResponse("web.communities.modmail-thread.default"),
        "/api/v1/communities/builders" => ApiFixtureLoader.LoadResponse("web.communities.show.default"),
        "/api/v1/communities/builders/members" => ApiFixtureLoader.LoadResponse("web.communities.members.default"),
        "/api/v1/communities/builders/posts" => ApiFixtureLoader.LoadResponse("web.communities.posts.default"),
        _ when path.EndsWith("/counts", StringComparison.Ordinal) => ApiFixtureLoader.LoadResponse("web.communities.list-items.counts.default"),
        _ => throw new Xunit.Sdk.XunitException(path),
      });
    }

    private async Task<HttpResponseMessage> DelayedHeaderAsync(CancellationToken cancellationToken)
    {
      HeaderRequested.SetResult();
      await ReleasePage.Task.WaitAsync(cancellationToken);
      return await Respond(ApiFixtureLoader.LoadResponse("web.communities.modmail-thread.default"));
    }

    private async Task<HttpResponseMessage> PreviousPageAsync(CancellationToken cancellationToken)
    {
      await ReleasePage.Task.WaitAsync(cancellationToken);
      if (FailReload) throw new HttpRequestException("Delayed read failed");
      return await Respond(Page([]));
    }

    private async Task<HttpResponseMessage> ConfirmReplyAsync(Guid key, CancellationToken cancellationToken)
    {
      if (PendingReply is not null) await PendingReply.Task.WaitAsync(cancellationToken);
      return await Respond("""{"message":""" + Committed[key] + "}");
    }

    private static string Page(IEnumerable<string> rows) =>
        """{"results":[""" + string.Join(",", rows) + """],"page_info":{"has_next_page":false}}""";

    private static Task<HttpResponseMessage> Respond(string json) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
  }
}
