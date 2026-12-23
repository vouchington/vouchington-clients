using System.Text.Json;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Topics;
using Xunit;

namespace Voucha.Client.Core.Tests.Topics;

public sealed class TopicFollowersViewModelTests
{
  private const string Exact = "native.topics.follow-context.exact-page";
  private const string LowerBound = "native.topics.follow-context.lower-bound-page";
  private const string Continuation = "native.topics.follow-context.continuation-page";

  [Fact]
  public async Task ExactZeroStaysHidden()
  {
    var (model, _) = Model(Page(0, isExact: true, [], cursor: null));

    await LoadAsync(model);

    Assert.True(model.HasPage);
    Assert.False(model.IsVisible);
    Assert.False(model.HasAction);
  }

  [Fact]
  public async Task ExactCountKeepsServerOrderAndOffersNoContinuation()
  {
    var (model, service) = Model(Fixture(Exact));

    await LoadAsync(model);
    await model.ContinueAsync(TestContext.Current.CancellationToken);

    Assert.True(model.IsVisible);
    Assert.Equal("2", model.CountLabel);
    Assert.Equal(["ada", "grace"], model.Users.Select(user => user.DisplayName));
    Assert.Equal("/user/ada", model.Users[0].TargetPath);
    Assert.False(model.HasAction);
    Assert.Single(service.Requests);
  }

  [Fact]
  public async Task LowerBoundContinuationMergesWithoutSumming()
  {
    var first = Fixture(Exact) with { FollowingTopicFollowers = Fixture(LowerBound).FollowingTopicFollowers };
    var (model, service) = Model(first, Fixture(Continuation));

    await LoadAsync(model);
    Assert.Equal("1+", model.CountLabel);
    Assert.Equal("Keep looking", model.ActionLabel);
    await model.ContinueAsync(TestContext.Current.CancellationToken);

    Assert.Equal([("topic-1", null), ("topic-1", "fixture-topic-follower-cursor")], service.Requests);
    Assert.Equal(["ada", "grace", "linus"], model.Users.Select(user => user.DisplayName));
    Assert.Equal("3+", model.CountLabel);
    Assert.False(model.HasAction);
  }

  [Fact]
  public async Task RepeatedUsersAppearOnceAndThePreviewStopsAtFive()
  {
    var (model, _) = Model(
        Page(3, isExact: false, ["a", "b", "c"], "one"),
        Page(4, isExact: false, ["c", "d", "e", "f"], "two"));

    await LoadAsync(model);
    await model.ContinueAsync(TestContext.Current.CancellationToken);

    Assert.Equal(["a", "b", "c", "d", "e"], model.Users.Select(user => user.Id));
    Assert.Equal("6+", model.CountLabel);
    Assert.False(model.CanKeepLooking);
  }

  [Fact]
  public async Task EmptyPageWithACursorKeepsLooking()
  {
    var (model, service) = Model(Page(0, isExact: false, [], "opaque+/="), Fixture(Continuation));

    await LoadAsync(model);
    Assert.True(model.IsVisible);
    Assert.True(model.HasNoMatchesYet);
    Assert.False(model.HasCount);
    Assert.True(model.CanRunAction);
    await model.ContinueAsync(TestContext.Current.CancellationToken);

    Assert.Equal("opaque+/=", service.Requests[1].After);
    Assert.False(model.HasNoMatchesYet);
  }

  [Fact]
  public async Task FailedPagesCanBeRetriedWithoutLosingWhatLoaded()
  {
    var (model, service) = Model(null, Fixture(LowerBound), null, Fixture(Continuation));

    await LoadAsync(model);
    Assert.True(model.IsVisible);
    Assert.True(model.HasFailed);
    Assert.Equal("Try Again", model.ActionLabel);
    await model.ContinueAsync(TestContext.Current.CancellationToken);
    Assert.False(model.HasFailed);
    await model.ContinueAsync(TestContext.Current.CancellationToken);
    Assert.True(model.HasFailed);
    Assert.Equal(["ada"], model.Users.Select(user => user.DisplayName));
    await model.ContinueAsync(TestContext.Current.CancellationToken);

    Assert.False(model.HasFailed);
    Assert.Equal(3, model.Users.Count);
    Assert.Equal(
        [null, null, "fixture-topic-follower-cursor", "fixture-topic-follower-cursor"],
        service.Requests.Select(request => request.After));
  }

  [Theory]
  [InlineData("topic-2", "viewer-1")]
  [InlineData("topic-1", "viewer-2")]
  [InlineData("topic-1", null)]
  public async Task ResponsesForAPreviousTopicOrViewerAreDropped(string topicId, string? viewerId)
  {
    var pending = new TaskCompletionSource<TopicFollowContextResponse>();
    var service = new FollowContextService(pending.Task, Task.FromResult(Page(0, isExact: true, [], cursor: null)));
    var model = new TopicFollowersViewModel(service, UiLocalization.English);
    var stale = LoadAsync(model);

    await model.LoadAsync(topicId, viewerId, TestContext.Current.CancellationToken);
    pending.SetResult(Fixture(Exact));
    await stale;

    Assert.Empty(model.Users);
    Assert.False(model.IsVisible);
    Assert.Equal(viewerId is null ? 1 : 2, service.Requests.Count);
  }

  [Fact]
  public async Task VotesWithNoFollowersShowBothGroupsAndTheEmptyFollowersLine()
  {
    var (model, _) = Model(WithVotes(Page(0, isExact: true, [], cursor: null), Group(1, "river"), Group(0)));

    await LoadAsync(model);

    Assert.True(model.IsVisible);
    Assert.Equal(["Positive signals for this topic", "Negative signals for this topic"],
        model.VoteGroups.Select(group => group.Title));
    var (positive, negative) = (model.VoteGroups[0], model.VoteGroups[1]);
    Assert.Equal("1", positive.CountLabel);
    Assert.Equal("/user/river", Assert.Single(positive.Users).TargetPath);
    Assert.False(positive.IsEmpty);
    Assert.False(positive.HasOverflow);
    Assert.Equal("0", negative.CountLabel);
    Assert.True(negative.IsEmpty);
    Assert.Equal("No followed users left a negative signal for this topic yet.", negative.EmptyText);
    Assert.Equal("No followed users left a positive signal for this topic yet.", positive.EmptyText);
    Assert.True(model.HasNoFollowers);
    Assert.False(model.HasNoMatchesYet);
    Assert.True(model.HasCount);
    Assert.Equal("0", model.CountLabel);
  }

  [Fact]
  public async Task ExactTotalsLargerThanTheListsSayHowManyMore()
  {
    var (model, _) = Model(WithVotes(Page(7, isExact: true, ["a"], cursor: null), Group(3, "b"), Group(2, "c", "d")));

    await LoadAsync(model);

    Assert.Equal("and 6 more", model.FollowerOverflowLabel);
    Assert.True(model.HasFollowerOverflow);
    Assert.Equal("and 2 more", model.VoteGroups[0].OverflowLabel);
    Assert.False(model.VoteGroups[1].HasOverflow);
  }

  [Fact]
  public async Task LowerBoundTotalKeepsLookingInsteadOfSayingHowManyMore()
  {
    var (model, _) = Model(Page(7, isExact: false, ["a"], "one"));

    await LoadAsync(model);

    Assert.False(model.HasFollowerOverflow);
    Assert.False(model.HasNoFollowers);
    Assert.Equal("7+", model.CountLabel);
    Assert.True(model.CanKeepLooking);
  }

  [Fact]
  public async Task VoteGroupsFromTheFirstPageStayAfterAContinuationAndClearOnReset()
  {
    var first = WithVotes(Fixture(LowerBound), Group(1, "river"), Group(1, "sam"));
    var (model, _) = Model(first, Fixture(Continuation));

    await LoadAsync(model);
    await model.ContinueAsync(TestContext.Current.CancellationToken);

    Assert.Equal(["ada", "grace", "linus"], model.Users.Select(user => user.DisplayName));
    Assert.Equal(["river", "sam"], model.VoteGroups.SelectMany(group => group.Users).Select(user => user.DisplayName));
    model.Reset();
    Assert.Empty(model.VoteGroups);
  }

  [Fact]
  public async Task SignedOutViewerSendsNothingAndCancellationIsNotAFailure()
  {
    var service = new FollowContextService(Task.FromCanceled<TopicFollowContextResponse>(new CancellationToken(true)));
    var model = new TopicFollowersViewModel(service, UiLocalization.English);

    await model.LoadAsync("topic-1", null, TestContext.Current.CancellationToken);
    Assert.Empty(service.Requests);
    await model.LoadAsync("topic-1", "viewer-1", new CancellationToken(true));

    Assert.False(model.HasFailed);
    Assert.False(model.IsLoading);
  }

  [Fact]
  public async Task FollowersWithoutAnyNameAreNotShownByAccountId()
  {
    var page = Decode("""
        {"following_topic_followers":{"total":2,"total_is_exact":true,"next_cursor":null,
          "users":[{"id":"user-1","username":"ada"},{"id":"user-2","username":null}]},
         "positive_by_following":{"total":0,"users":[]},"negative_by_following":{"total":0,"users":[]}}
        """);
    var service = new FollowContextService(Task.FromResult(page));
    var model = new TopicFollowersViewModel(service, UiLocalization.English);

    await LoadAsync(model);

    Assert.Equal(["ada", "Deleted user"], model.Users.Select(user => user.DisplayName));
    Assert.EndsWith("/user-2", model.Users[1].TargetPath, StringComparison.Ordinal);
  }

  [Fact]
  public async Task AShownDeletedUserNameFollowsALocaleChange()
  {
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var page = Page(1, true, ["user-1"], null);
    var user = page.FollowingTopicFollowers.Users[0] with { Username = null };
    page = page with { FollowingTopicFollowers = page.FollowingTopicFollowers with { Users = [user] } };
    var model = new TopicFollowersViewModel(
        new FollowContextService(Task.FromResult(page)), new UiLocalization(controller));
    await LoadAsync(model);
    var shown = model.Users;
    Assert.Equal("Deleted user", Assert.Single(shown).DisplayName);

    controller.ApplySavedLocale("es");
    model.OnUiLocaleChanged();

    Assert.Equal("Usuario eliminado", Assert.Single(model.Users).DisplayName);
    // A new list makes the bound follower buttons read their names again.
    Assert.NotSame(shown, model.Users);
  }

  [Fact]
  public async Task VoteGroupsFollowALanguageChange()
  {
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var unnamed = new TopicFollowVoteUsers(1, [new PublicUser("account-1", null)]);
    var service = new FollowContextService(
        Task.FromResult(WithVotes(Page(0, isExact: true, [], cursor: null), unnamed, Group(0))));
    var model = new TopicFollowersViewModel(service, new UiLocalization(controller));
    await LoadAsync(model);
    var shown = model.VoteGroups;
    Assert.Equal("Deleted user", Assert.Single(shown[0].Users).DisplayName);

    var notified = new List<string?>();
    model.PropertyChanged += (_, change) => notified.Add(change.PropertyName);

    controller.ApplySavedLocale("es");
    model.OnUiLocaleChanged();

    // An empty name tells the page to read every binding again, VoteGroups included.
    Assert.Contains(string.Empty, notified);
    var translated = model.VoteGroups;
    // A new list makes the bound groups and their buttons read their text again.
    Assert.NotSame(shown, translated);
    Assert.Equal("Usuario eliminado", Assert.Single(translated[0].Users).DisplayName);
    Assert.NotEqual(shown[0].Title, translated[0].Title);
    Assert.NotEqual(shown[1].EmptyText, translated[1].EmptyText);
  }

  private static Task LoadAsync(TopicFollowersViewModel model) =>
      model.LoadAsync("topic-1", "viewer-1", TestContext.Current.CancellationToken);

  private static (TopicFollowersViewModel Model, FollowContextService Service) Model(
      params TopicFollowContextResponse?[] pages)
  {
    var service = new FollowContextService([.. pages.Select(page => page is null
        ? Task.FromException<TopicFollowContextResponse>(new HttpRequestException("offline"))
        : Task.FromResult(page))]);
    return (new TopicFollowersViewModel(service, UiLocalization.English), service);
  }

  private static TopicFollowContextResponse Fixture(string id) => Decode(ApiFixtureLoader.LoadResponse(id));

  private static TopicFollowContextResponse Decode(string json) =>
      JsonSerializer.Deserialize<TopicFollowContextResponse>(json, VouchaApiJson.Options)!;

  private static TopicFollowContextResponse WithVotes(
      TopicFollowContextResponse page, TopicFollowVoteUsers positive, TopicFollowVoteUsers negative) =>
      page with { PositiveByFollowing = positive, NegativeByFollowing = negative };

  private static TopicFollowVoteUsers Group(int total, params string[] users) =>
      new(total, [.. users.Select(id => new PublicUser(id, id))]);

  private static TopicFollowContextResponse Page(int total, bool isExact, string[] users, string? cursor)
  {
    var body = JsonNode.Parse(ApiFixtureLoader.LoadResponse(LowerBound))!;
    body["following_topic_followers"] = new JsonObject
    {
      ["total"] = total,
      ["total_is_exact"] = isExact,
      ["users"] = new JsonArray([.. users.Select(id => new JsonObject { ["id"] = id, ["username"] = id })]),
      ["next_cursor"] = cursor,
    };
    return Decode(body.ToJsonString());
  }

  private sealed class FollowContextService(params Task<TopicFollowContextResponse>[] responses) : ITopicsService
  {
    private readonly Queue<Task<TopicFollowContextResponse>> queued = new(responses);

    public List<(string TopicId, string? After)> Requests { get; } = [];

    public Task<TopicFollowContextResponse> FetchTopicFollowContextAsync(
        string topicIdOrSlug,
        string? after = null,
        CancellationToken cancellationToken = default)
    {
      Requests.Add((topicIdOrSlug, after));
      return queued.Dequeue();
    }

    public Task<TopicSearchResponse> SearchAsync(string query, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<TopicResponse> FetchTopicAsync(string topicIdOrSlug, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<TopicMutationResponse> CreateTopicAsync(CreateTopicRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<TopicMutationResponse> UpdateTopicAsync(string topicIdOrSlug, UpdateTopicBody body, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<RssFeedsResponse> FetchRssFeedsForTopicAsync(string topicId, RssFeedEnabledFilter? enabled = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task FollowTopicAsync(string topicId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task UnfollowTopicAsync(string topicId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task FollowSourceAsync(string rssFeedId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task UnfollowSourceAsync(string rssFeedId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task UpdateSourceAsync(string rssFeedId, UpdateRssFeedBody body, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<ListResponse<TopicAlias>> FetchTopicAliasesAsync(string topicId, string? after = null, int? limit = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<ListResponse<TopicAdditionalHostname>> FetchTopicAdditionalHostnamesAsync(string topicId, string? after = null, int? limit = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task CreateTopicAliasesAsync(string topicId, CreateTopicAliasesBody body, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task DeleteTopicAliasAsync(string topicId, string aliasId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<TopicAdditionalHostnameResponse> CreateTopicAdditionalHostnameAsync(string topicId, string hostname, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task DeleteTopicAdditionalHostnameAsync(string topicId, string hostnameId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<TopicMergeResponse> MergeTopicAliasesAsync(string sourceTopicId, string destinationIdOrSlug, CancellationToken cancellationToken = default) => throw new NotSupportedException();
  }
}
