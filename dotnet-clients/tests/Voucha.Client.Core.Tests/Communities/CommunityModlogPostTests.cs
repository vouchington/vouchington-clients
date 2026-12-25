using System.Text.Json;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed partial class CommunityModlogPostTests
{
  private const string ModlogPath = "/api/v1/communities/community-1/modlog";
  private const string FeedbackPath = "/api/v1/communities/community-1/automod/recent-actions/source-1/feedback";

  [Fact]
  public async Task RowsNameEachPostStateAndLinkOnlyTheOnesThatOpen()
  {
    var (model, _) = await LoadAsync(Page(
    [
      new("open", Post: """{"title":"Open post","slug":"open-post","declared_language":"ar"}"""),
      new("closed", Post: """{"title":"Closed post","can_open":false}"""),
      new("gone", Post: """{"title_state":"deleted","title":null}"""),
      new("hidden", Post: """{"title_state":"unavailable","title":null}"""),
      new("untitled", Post: """{"title":null}"""),
      new("newer", Post: """{"title_state":"archived","title":"Hidden"}"""),
      new("comment", Post: """{"post_type":"comment","title":null,"root_post_id":"root-1","root_post_type":"discussion","root_slug":"root-post"}"""),
      new("gone-comment", Post: """{"post_type":"comment","title_state":"deleted","title":null}"""),
      new("hidden-comment", Post: """{"post_type":"comment","title_state":"unavailable","title":null}"""),
    ]));

    CommunityModlogDetails Details(string id) => model.Moderation.Single(row => row.Id == id).Modlog!;
    Assert.Equal("Open post", Text(Details("open").TitleText));
    Assert.Equal("/discussion/open-post", Details("open").LinkPath);
    Assert.Equal("RightToLeft", Details("open").TitleFlowDirection);
    Assert.Equal("Closed post", Text(Details("closed").TitleText));
    Assert.Null(Details("closed").LinkPath);
    Assert.Equal("This post was deleted.", Text(Details("gone").TitleText));
    Assert.Equal("This post is unavailable.", Text(Details("hidden").TitleText));
    Assert.Null(Details("hidden").LinkPath);
    Assert.Equal("Untitled post", Text(Details("untitled").TitleText));
    Assert.Equal("This post is unavailable.", Text(Details("newer").TitleText));
    Assert.Null(Details("newer").LinkPath);
    Assert.Equal("Comment", Text(Details("comment").TitleText));
    Assert.Equal("/discussion/root-post/comment/post-comment", Details("comment").LinkPath);
    Assert.Equal("This comment was deleted.", Text(Details("gone-comment").TitleText));
    Assert.Equal("This comment is unavailable.", Text(Details("hidden-comment").TitleText));
  }

  [Fact]
  public async Task RowsShowTheRuleAndOfferReinstateOnlyForRemovals()
  {
    var (model, _) = await LoadAsync(Page(
    [
      // The usual rule removal: the viewer cannot open the post, and can still reinstate it.
      new("ruled", Post: """{"can_open":false,"reinstate_source_key":"source-1"}""",
          Rule: """{"rule_text":"No referral links"}"""),
      new("rejected", "reject", """{"reinstate_source_key":"source-2"}""", """{"rule_text":null}"""),
      new("approved", "approve", """{"reinstate_source_key":"source-3"}"""),
      new("unrecoverable"),
    ]));

    var rows = model.Moderation.ToDictionary(row => row.Id, row => row.Modlog!);
    Assert.Null(rows["ruled"].LinkPath);
    Assert.Equal("Rule: No referral links", Text(rows["ruled"].RuleText));
    // A server from before rules were recorded per entry can send a null wording.
    Assert.Null(rows["rejected"].RuleText);
    Assert.Null(rows["approved"].RuleText);
    Assert.Equal(
        ["source-1", "source-2", null, null],
        new[] { "ruled", "rejected", "approved", "unrecoverable" }.Select(id => rows[id].ReinstateSourceKey));
  }

  [Theory]
  [InlineData(true, "Post reinstated")]
  [InlineData(false, "Label saved. The post was not reinstated.")]
  public async Task ReinstateSendsFeedbackThenReadsTheLoadedRowsAgain(bool applied, string message)
  {
    var offered = Page([new("row", Post: """{"can_open":false,"reinstate_source_key":"community_prompt:post-1"}""")]);
    var after = Page([new("new", "approve"), new("row")]);
    var (model, handler) = await LoadAsync(offered, Feedback(applied), new(after));

    Assert.Equal(applied, await model.ReinstateModlogPostAsync("row", TestContext.Current.CancellationToken));

    var sent = Assert.Single(handler.Requests, request => request.Method == HttpMethod.Post);
    // The key is opaque and sent as one escaped path segment.
    Assert.Equal(FeedbackPath.Replace("source-1", "community_prompt%3Apost-1", StringComparison.Ordinal), sent.PathAndQuery);
    var body = JsonNode.Parse(sent.Body!)!.AsObject().Where(pair => pair.Value is not null);
    Assert.Equal(
        ["action=reinstate", "outcome=false_positive"],
        body.Select(pair => $"{pair.Key}={pair.Value}").Order(StringComparer.Ordinal));
    Assert.Equal(["new", "row"], model.Moderation.Select(row => row.Id));
    Assert.Null(model.Moderation[1].Modlog!.ReinstateSourceKey);
    Assert.Equal("row", model.ModlogReinstate.ResultRowId);
    Assert.Null(model.ModlogReinstate.SendingRowId);
    Assert.Equal(message, Text(model.ModlogReinstate.Result));
  }

  [Fact]
  public async Task ProducerHistoryShowsEveryPostStateAndACommentReinstateThatAppliedNothing()
  {
    var page = ApiFixtureLoader.LoadResponse("native.communities.modlog.posts");
    var (model, handler) = await LoadAsync(
        page,
        new RecordedResponse(ApiFixtureLoader.LoadResponse("native.communities.automod-feedback.create.not-applied")),
        new(page));

    static string Id(int suffix) => $"70000000-0000-7000-8000-00000000{suffix}";
    CommunityModlogDetails Details(int suffix) => model.Moderation.Single(row => row.Id == Id(suffix)).Modlog!;
    Assert.Equal("Un titre en français", Text(Details(9870).TitleText));
    Assert.Equal("/discussion/un-titre-en-francais", Details(9870).LinkPath);
    Assert.Equal("fr", Details(9870).DeclaredLanguage);
    Assert.Equal("Rule: No adverts.", Text(Details(9870).RuleText));
    Assert.Null(Details(9871).LinkPath);
    Assert.StartsWith("community_prompt:", Details(9871).ReinstateSourceKey, StringComparison.Ordinal);
    Assert.Equal("Rule: No referral links.", Text(Details(9871).RuleText));
    Assert.Equal("Rule: No spoilers.", Text(Details(9872).RuleText));
    Assert.Null(Details(9872).ReinstateSourceKey);
    Assert.Equal("This post was deleted.", Text(Details(9873).TitleText));
    Assert.Equal("This post is unavailable.", Text(Details(9874).TitleText));
    Assert.Equal("Comment", Text(Details(9875).TitleText));
    Assert.Equal($"/discussion/discussion-with-a-removed-comment/comment/{Id(9855)}", Details(9875).LinkPath);
    Assert.Null(Details(9875).RuleText);

    Assert.False(await model.ReinstateModlogPostAsync(Id(9875), TestContext.Current.CancellationToken));

    var sent = Assert.Single(handler.Requests, request => request.Method == HttpMethod.Post);
    Assert.EndsWith($"/agent_moderation%3A{Id(9845)}/feedback", sent.PathAndQuery, StringComparison.Ordinal);
    Assert.Equal("Label saved. The post was not reinstated.", Text(model.ModlogReinstate.Result));
    Assert.Equal(Id(9875), model.ModlogReinstate.ResultRowId);
  }

  [Fact]
  public async Task ReinstateReadsEveryLoadedPageAgain()
  {
    var first = Page([new("one")], "cursor-1");
    var second = Page([new("two", Post: """{"reinstate_source_key":"source-1"}""")]);
    var (model, handler) = await LoadAsync(first, new(second), Feedback(true), new(first), new(second));
    await model.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);

    await model.ReinstateModlogPostAsync("two", TestContext.Current.CancellationToken);

    Assert.Equal(["one", "two"], model.Moderation.Select(row => row.Id));
    Assert.False(model.HasMoreCommunityList);
    Assert.Equal(
        [ModlogPath, $"{ModlogPath}?after=cursor-1", ModlogPath, $"{ModlogPath}?after=cursor-1"],
        handler.Requests.Where(request => request.PathAndQuery!.StartsWith(ModlogPath, StringComparison.Ordinal))
            .Select(request => request.PathAndQuery));
  }

  [Fact]
  public async Task ReinstateKeepsTheRowsWhenTheServerRepeatsACursor()
  {
    var first = Page([new("one")], "cursor-1");
    var second = Page([new("two", Post: """{"reinstate_source_key":"source-1"}""")]);
    // Neither page holds the last row again, and both end at the same cursor. A third read has no answer.
    var (model, handler) = await LoadAsync(first, new(second), Feedback(true), new(first), new(first));
    await model.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);

    Assert.True(await model.ReinstateModlogPostAsync("two", TestContext.Current.CancellationToken));

    Assert.Equal(["one", "two"], model.Moderation.Select(row => row.Id));
    Assert.Equal(4, handler.Requests.Count(request =>
        request.PathAndQuery!.StartsWith(ModlogPath, StringComparison.Ordinal)));
    Assert.Null(model.ModlogReinstate.SendingRowId);
  }

  [Fact]
  public async Task FailedReinstateKeepsTheRowAndOffersItAgain()
  {
    var offered = Page([new("row", Post: """{"reinstate_source_key":"source-1"}""")]);
    var (model, _) = await LoadAsync(
        offered, new("{}", System.Net.HttpStatusCode.InternalServerError), new(offered));

    Assert.False(await model.ReinstateModlogPostAsync("row", TestContext.Current.CancellationToken));

    Assert.Equal("Failed to save automod review", Text(model.ModlogReinstate.Result));
    Assert.Null(model.ModlogReinstate.SendingRowId);
    Assert.Equal("source-1", Assert.Single(model.Moderation).Modlog!.ReinstateSourceKey);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ReinstateSendsOnceAndDropsALateAnswer(bool accountChanged)
  {
    var page = Page([new("row", Post: """{"reinstate_source_key":"source-1"}""")]);
    var gate = new TaskCompletionSource();
    var session = new AccountStore();
    // A reload reads the whole surface again before the held answer arrives.
    RecordedResponse[] reload = accountChanged ? [] : [.. Bootstrap(), new(page)];
    var (model, handler) = await LoadAsync(session, gate.Task, page, [Feedback(true), .. reload]);

    var send = model.ReinstateModlogPostAsync("row", TestContext.Current.CancellationToken);
    Assert.False(await model.ReinstateModlogPostAsync("row", TestContext.Current.CancellationToken));
    if (accountChanged)
    {
      session.Current = SessionSnapshot.Anonymous;
    }
    else
    {
      await model.LoadSurfaceAsync(
          "community-1", CommunityDetailSurfaceSection.Modlog, TestContext.Current.CancellationToken);
      Assert.False(await model.ReinstateModlogPostAsync("row", TestContext.Current.CancellationToken));
    }
    gate.SetResult();

    Assert.False(await send);
    Assert.Single(handler.Requests, request => request.Method == HttpMethod.Post);
    Assert.Null(model.ModlogReinstate.Result);
    Assert.Null(model.ModlogReinstate.SendingRowId);
  }

  [Theory]
  [InlineData("/modlog", false)]
  [InlineData("/modlog", true)]
  [InlineData("/communities/community-1", false)]
  [InlineData("/communities/community-1", true)]
  public async Task AnEarlierAccountsLateLoadLeavesTheNewerHistory(string heldPath, bool fails)
  {
    var earlier = new RecordedResponse(
        fails ? "{}" : Page([new("earlier")], "earlier-cursor"),
        fails ? System.Net.HttpStatusCode.InternalServerError : System.Net.HttpStatusCode.OK);
    var newer = new RecordedResponse(Page([new("newer")], "newer-cursor"));
    // A held community read never goes on to the lists or the history.
    var holdsDetail = heldPath != "/modlog";
    RecordedResponse[] responses = holdsDetail
        ? [fails ? earlier : Bootstrap()[0], .. Bootstrap(), newer, new(Page([]))]
        : [.. Bootstrap(), earlier, .. Bootstrap(), newer, new(Page([]))];
    var gate = new TaskCompletionSource();
    var session = new AccountStore();
    var (model, handler) = Model(session, gate.Task, request =>
        request.RequestUri!.AbsolutePath.EndsWith(heldPath, StringComparison.Ordinal), responses);

    var first = model.LoadSurfaceAsync(
        "community-1", CommunityDetailSurfaceSection.Modlog, TestContext.Current.CancellationToken);
    session.Current = SessionSnapshot.Anonymous;
    await model.LoadSurfaceAsync(
        "community-1", CommunityDetailSurfaceSection.Modlog, TestContext.Current.CancellationToken);
    var sent = handler.Requests.Count;
    gate.SetResult();
    await first;

    Assert.Equal(sent, handler.Requests.Count);
    Assert.Equal("newer", Assert.Single(model.Moderation).Id);
    Assert.Equal(LoadState.Loaded, model.State);
    Assert.Null(model.ErrorMessage);
    await model.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);
    Assert.Contains("newer-cursor", handler.Requests[^1].PathAndQuery, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ALateAnswerForAnotherAccountAddsNothing(bool nextPage)
  {
    var gate = new TaskCompletionSource();
    var session = new AccountStore();
    RecordedResponse[] responses = nextPage
        ? [.. Bootstrap(), new(Page([new("row")], "cursor-1")), new(Page([new("earlier")]))]
        : [.. Bootstrap(), new(Page([new("earlier")], "cursor-1"))];
    var (model, _) = Model(session, gate.Task, request => nextPage
        ? request.RequestUri!.Query.Contains("cursor-1", StringComparison.Ordinal)
        : request.RequestUri!.AbsolutePath.EndsWith("/modlog", StringComparison.Ordinal), responses);
    var load = model.LoadSurfaceAsync(
        "community-1", CommunityDetailSurfaceSection.Modlog, TestContext.Current.CancellationToken);
    if (nextPage)
    {
      await load;
      load = model.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);
    }

    session.Current = SessionSnapshot.Anonymous;
    gate.SetResult();
    await load;

    Assert.DoesNotContain(model.Moderation, row => row.Id == "earlier");
    Assert.Equal(nextPage, model.HasMoreCommunityList);
  }

  [Fact]
  public async Task ALateFailureLeavesANewerLoadOfAnotherSection()
  {
    var gate = new TaskCompletionSource();
    var (model, _) = Model(new AccountStore(), gate.Task, _ => true,
        [new("{}", System.Net.HttpStatusCode.InternalServerError), .. Bootstrap()]);

    var first = model.LoadSurfaceAsync("community-1", cancellationToken: TestContext.Current.CancellationToken);
    await model.LoadSurfaceAsync("community-1", cancellationToken: TestContext.Current.CancellationToken);
    gate.SetResult();
    await first;

    Assert.Equal(LoadState.Loaded, model.State);
    Assert.Null(model.ErrorMessage);
  }

  [Fact]
  public async Task SwitchingSectionWhileTheCommunityLoadsStillFinishesIt()
  {
    var gate = new TaskCompletionSource();
    var (model, _) = Model(new AccountStore(), gate.Task, _ => true, Bootstrap());

    var load = model.LoadSurfaceAsync(
        "community-1", CommunityDetailSurfaceSection.Modlog, TestContext.Current.CancellationToken);
    await model.SelectSectionAsync(CommunityDetailSurfaceSection.Overview, TestContext.Current.CancellationToken);
    gate.SetResult();
    await load;

    Assert.Equal(LoadState.Loaded, model.State);
    Assert.NotNull(model.Community);
  }

  [Theory]
  [InlineData(true, false)]
  [InlineData(false, true)]
  public async Task AnAccountChangeDuringTheCommunityLoadNeverLeavesItLoading(bool wasSignedIn, bool kept)
  {
    var gate = new TaskCompletionSource();
    var session = new AccountStore();
    if (!wasSignedIn) session.Current = SessionSnapshot.Anonymous;
    var (model, _) = Model(session, gate.Task, _ => true, Bootstrap());

    var load = model.LoadSurfaceAsync("community-1", cancellationToken: TestContext.Current.CancellationToken);
    session.Current = wasSignedIn ? SessionSnapshot.Anonymous : SessionSnapshotForTests.Authenticated;
    gate.SetResult();
    await load;

    Assert.Equal(kept ? LoadState.Loaded : LoadState.Idle, model.State);
    Assert.Equal(kept, model.Community is not null);
  }

  [Fact]
  public async Task LoadMoreDuringAReloadSendsNothing()
  {
    var gate = new TaskCompletionSource();
    var reads = 0;
    var (model, handler) = Model(
        new AccountStore(),
        gate.Task,
        request => request.RequestUri!.AbsolutePath.EndsWith("/communities/community-1", StringComparison.Ordinal) &&
            ++reads == 2,
        [.. Bootstrap(), new(Page([new("row")], "cursor-1")), .. Bootstrap(), new(Page([new("row")]))]);
    await model.LoadSurfaceAsync(
        "community-1", CommunityDetailSurfaceSection.Modlog, TestContext.Current.CancellationToken);

    var reload = model.LoadSurfaceAsync(
        "community-1", CommunityDetailSurfaceSection.Modlog, TestContext.Current.CancellationToken);
    var sent = handler.Requests.Count;
    Assert.False(model.CanLoadMoreCommunityList);
    await model.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);

    Assert.Equal(sent, handler.Requests.Count);
    gate.SetResult();
    await reload;
  }

  [Fact]
  public async Task ReinstateClearsAFailedLoadMoreError()
  {
    var first = Page([new("row", Post: """{"reinstate_source_key":"source-1"}""")], "cursor-1");
    var (model, _) = await LoadAsync(
        first, new("{}", System.Net.HttpStatusCode.InternalServerError), Feedback(true), new(Page([new("row")])));
    await model.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);
    Assert.NotNull(model.CommunityListPaginationErrorMessage);

    await model.ReinstateModlogPostAsync("row", TestContext.Current.CancellationToken);

    Assert.Null(model.CommunityListPaginationErrorMessage);
    Assert.False(model.HasMoreCommunityList);
  }

  [Fact]
  public async Task AFailedReloadKeepsNoEarlierHistory()
  {
    var (model, _) = await LoadAsync(
        Page([new("row")]), [.. Bootstrap(), new("{}", System.Net.HttpStatusCode.Forbidden)]);

    await model.LoadSurfaceAsync(
        "community-1", CommunityDetailSurfaceSection.Modlog, TestContext.Current.CancellationToken);

    Assert.Empty(model.Moderation);
  }

  private static string? Text(UiText? text) => text is { } value ? UiLocalization.English.Resolve(value) : null;

  private static RecordedResponse Feedback(bool applied) =>
      new(applied ? """{"applied_action":true}""" : """{"applied_action":false}""");

  private static RecordedResponse[] Bootstrap() =>
  [
    new(ApiFixtureLoader.LoadResponse("web.communities.show.default")),
    new(ApiFixtureLoader.LoadResponse("web.communities.members.default")),
    new(ApiFixtureLoader.LoadResponse("web.communities.posts.default")),
    new(ApiFixtureLoader.LoadResponse("web.communities.list-items.counts.default")),
  ];

  private static Task<(CommunityDetailViewModel Model, RecordingHandler Handler)> LoadAsync(
      string page, params RecordedResponse[] responses) =>
      LoadAsync(new AccountStore(), Task.CompletedTask, page, responses);

  private static async Task<(CommunityDetailViewModel Model, RecordingHandler Handler)> LoadAsync(
      AccountStore session, Task feedbackGate, string page, RecordedResponse[] responses)
  {
    var handler = new RecordingHandler([.. Bootstrap(), new(page), .. responses]);
    var http = new HttpClient(new HeldRequestHandler(handler, feedbackGate, request => request.Method == HttpMethod.Post))
    {
      BaseAddress = new Uri("https://api.test"),
    };
    var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), session);
    await model.LoadSurfaceAsync(
        "community-1", CommunityDetailSurfaceSection.Modlog, TestContext.Current.CancellationToken);
    return (model, handler);
  }

  private static (CommunityDetailViewModel Model, RecordingHandler Handler) Model(
      AccountStore session, Task gate, Func<HttpRequestMessage, bool> holds, RecordedResponse[] responses)
  {
    var handler = new RecordingHandler(responses);
    var http = new HttpClient(new HeldRequestHandler(handler, gate, holds))
    {
      BaseAddress = new Uri("https://api.test"),
    };
    return (new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), session), handler);
  }

  private sealed record Entry(string Id, string Action = "remove", string Post = "{}", string? Rule = null);

  private static string Page(IReadOnlyList<Entry> entries, string? next = null)
  {
    var actions = new JsonObject();
    var posts = new JsonObject();
    var rules = new JsonObject();
    foreach (var entry in entries)
    {
      var postId = $"post-{entry.Id}";
      actions[entry.Id] = JsonNode.Parse(JsonSerializer.Serialize(new
      {
        id = entry.Id,
        action_type = entry.Action,
        post_id = postId,
        metadata = new { },
        created_at = "2026-01-01T00:00:00Z",
      }));
      var post = JsonNode.Parse(
          $$"""{"id":"{{postId}}","post_type":"discussion","title_state":"shown","title":"A post","can_open":true}""")!;
      foreach (var (key, value) in JsonNode.Parse(entry.Post)!.AsObject()) post[key] = value?.DeepClone();
      posts[postId] = post;
      if (entry.Rule is not null) rules[entry.Id] = JsonNode.Parse(entry.Rule);
    }

    return new JsonObject
    {
      ["results"] = new JsonArray([.. entries.Select(entry => new JsonObject { ["id"] = entry.Id })]),
      ["page_info"] = new JsonObject { ["has_next_page"] = next is not null, ["end_cursor"] = next },
      ["moderator_actions"] = actions,
      ["users"] = new JsonObject(),
      ["posts"] = posts,
      ["automod_rules"] = rules,
    }.ToJsonString();
  }

  private sealed class AccountStore : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; set; } = SessionSnapshotForTests.Authenticated;
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }

  /// <summary>Holds the answer to the first matching request until the gate opens.</summary>
  private sealed class HeldRequestHandler(HttpMessageHandler inner, Task gate, Func<HttpRequestMessage, bool> holds)
      : DelegatingHandler(inner)
  {
    private bool held;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var hold = !held && holds(request);
      held |= hold;
      var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
      if (hold) await gate.ConfigureAwait(false);
      return response;
    }
  }
}
