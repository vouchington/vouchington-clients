using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.ExperienceSeries;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.ExperienceSeries;

// The producer publishes no series fixture, so the responses here are written out.
public sealed class ExperienceSeriesViewModelTests
{
  [Theory]
  [InlineData(0, 2)]
  [InlineData(1, 1)]
  [InlineData(2, 0)]
  public void NeighborsKeepTheServerSplitAroundTheCurrentEntry(int previous, int next)
  {
    var post = Experience() with
    {
      ExperienceSeriesNeighbors = new(Members(previous), Members(next)),
    };
    var model = new ExperienceSeriesViewModel(Client(new RecordingHandler("{}")), post, "user-1");

    Assert.Equal(previous, model.Previous.Count);
    Assert.Equal(next, model.Next.Count);
    Assert.Equal(previous > 0, model.HasPrevious);
    Assert.Equal(next > 0, model.HasNext);
  }

  [Fact]
  public void APostWithoutASeriesOffersNothing()
  {
    var model = new ExperienceSeriesViewModel(Client(new RecordingHandler("{}")), Experience(), "user-1");

    Assert.False(model.CanFollow || model.CanAddFollowUp || model.HasPrevious || model.HasNext);
  }

  [Fact]
  public async Task FollowSendsOnceForADoubleTapAndRestoresOnFailure()
  {
    var handler = new RecordingHandler([
      new RecordedResponse("""{"bookmarks":{}}"""),
      new RecordedResponse("{}"),
      new RecordedResponse("{}", HttpStatusCode.ServiceUnavailable),
    ]);
    var gate = new GateHandler(handler);
    var model = new ExperienceSeriesViewModel(
        Client(gate), Experience() with { CanFollowExperienceSeries = true }, "user-1");
    await model.LoadAsync(TestContext.Current.CancellationToken);

    gate.Hold();
    var first = model.ToggleFollowAsync(TestContext.Current.CancellationToken);
    var second = model.ToggleFollowAsync(TestContext.Current.CancellationToken);
    gate.Release();
    await Task.WhenAll(first, second);

    Assert.True(model.IsFollowing);
    Assert.Equal("/api/v1/bookmarks/experience_series/post-1/follow", handler.Requests[1].PathAndQuery);
    Assert.Equal(2, handler.Requests.Count);

    await model.ToggleFollowAsync(TestContext.Current.CancellationToken);

    Assert.True(model.IsFollowing);
    Assert.True(model.HasError);
  }

  [Fact]
  public async Task ATimedOutFollowStateStillLetsTheMemberFollow()
  {
    var model = new ExperienceSeriesViewModel(
        Client(new TimeoutHandler()), Experience() with { CanFollowExperienceSeries = true }, "user-1");

    await model.LoadAsync(TestContext.Current.CancellationToken);

    Assert.True(model.IsFollowEnabled);
    Assert.False(model.IsFollowing);
  }

  [Fact]
  public async Task ATimedOutFirstSeriesPageOffersRetry()
  {
    var model = new ExperienceSeriesRelationshipsViewModel(Client(new TimeoutHandler()), new AccountStore("user-1"));

    await model.LoadAsync(TestContext.Current.CancellationToken);

    Assert.True(model.IsVisible);
    Assert.True(model.HasError);
    Assert.True(model.NeedsRetryOrMore);
  }

  [Fact]
  public async Task ReturningToTheListShowsASeriesFollowedSinceTheLastVisit()
  {
    var handler = new RecordingHandler([
      new RecordedResponse("""{"results":[],"page_info":{"has_next_page":false,"end_cursor":null}}"""),
      new RecordedResponse(Relationships),
    ]);
    var model = new ExperienceSeriesRelationshipsViewModel(Client(handler), new AccountStore("user-1"));
    await model.LoadAsync(TestContext.Current.CancellationToken);

    await model.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Equal("r1", Assert.Single(model.Rows).Id);
    Assert.Equal("/api/v1/my/experience-series?limit=25", handler.Requests[1].PathAndQuery);
  }

  [Fact]
  public void AReloadedSeriesEqualsItselfAndAChangedOneDoesNot()
  {
    var shown = new ExperienceSeriesNeighbors(Members(1), Members(2));

    Assert.Equal(shown, new ExperienceSeriesNeighbors(Members(1), Members(2)));
    Assert.NotEqual(shown, new ExperienceSeriesNeighbors(Members(1), Members(1)));
  }

  [Fact]
  public async Task RemovingKeepsTheOtherRelationshipAndAFailureKeepsTheRow()
  {
    var handler = new RecordingHandler([
      new RecordedResponse(Relationships),
      new RecordedResponse("", HttpStatusCode.NoContent),
      new RecordedResponse("{}", HttpStatusCode.ServiceUnavailable),
    ]);
    var model = new ExperienceSeriesRelationshipsViewModel(Client(handler), new AccountStore("user-1"));
    await model.LoadAsync(TestContext.Current.CancellationToken);

    await model.RemoveAsync("r1", "follow", TestContext.Current.CancellationToken);
    var row = Assert.Single(model.Rows);
    Assert.False(row.IsFollowed);
    Assert.True(row.IsSubscribed);
    Assert.False(model.HasError);

    await model.RemoveAsync("r1", "subscribe", TestContext.Current.CancellationToken);
    Assert.True(Assert.Single(model.Rows).IsSubscribed);
    Assert.True(model.HasError);
    Assert.Equal("/api/v1/my/experience-series/r1/subscribe", handler.Requests[2].PathAndQuery);
  }

  [Fact]
  public async Task AnotherAccountSeesNoneOfTheRowsOfTheFirst()
  {
    var handler = new RecordingHandler([
      new RecordedResponse(Relationships),
      new RecordedResponse("""{"results":[],"page_info":{"has_next_page":false,"end_cursor":null}}"""),
    ]);
    var store = new AccountStore("user-1");
    var model = new ExperienceSeriesRelationshipsViewModel(Client(handler), store);
    await model.LoadAsync(TestContext.Current.CancellationToken);

    store.SwitchTo("user-2");
    await model.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Empty(model.Rows);
    Assert.False(model.IsVisible);
  }

  [Fact]
  public async Task ALateListForTheFirstAccountIsDropped()
  {
    var gate = new GateHandler(new RecordingHandler([new RecordedResponse(Relationships)]));
    var store = new AccountStore("user-1");
    var model = new ExperienceSeriesRelationshipsViewModel(Client(gate), store);
    gate.Hold();
    var late = model.LoadAsync(TestContext.Current.CancellationToken);

    await store.SignOutAsync(TestContext.Current.CancellationToken);
    await model.LoadMoreAsync(TestContext.Current.CancellationToken);
    gate.Release();
    await late;

    Assert.Empty(model.Rows);
  }

  [Fact]
  public void CardsShowTheLatestEntriesOnlyWhenTheSeriesHoldsMoreThanThisPost()
  {
    var post = Experience();
    ExperienceSeriesMember[] both = [new("post-1", "Current"), new("post-2", "", "later")];

    var row = PostRows.From(post with { ExperienceSeriesPreview = both }, null, null, null);
    var alone = PostRows.From(post with { ExperienceSeriesPreview = [both[0]] }, null, null, null);

    Assert.Equal(["Current", "Untitled experience"], row.SeriesLatest.Select(link => link.Title));
    Assert.Equal([false, true], row.SeriesLatest.Select(link => link.IsLink));
    Assert.Equal("/experience/post-2", row.SeriesLatest[1].Path);
    Assert.All(row.SeriesLatest, link => Assert.Equal(
        NativeRouteDestinationId.PostDetail,
        NativeRouteCatalog.MatchingRoute(link.Path)?.Entry.DestinationId));
    Assert.False(alone.HasSeriesLatest);
    Assert.False(PostRows.From(post, null, null, null).HasSeriesLatest);
  }

  private const string Relationships = """
      {"results":[{"id":"r1","title":"First","followed_at":"2026-01-02T03:04:05Z","subscribed_at":"2026-01-02T03:04:05Z"}],
      "page_info":{"has_next_page":false,"end_cursor":null}}
      """;

  private static Post Experience() => new("post-1", "experience", "Title", "Body", "user-1");

  private static ExperienceSeriesMember[] Members(int count) =>
      Enumerable.Range(0, count).Select(index => new ExperienceSeriesMember($"m{index}", $"Entry {index}")).ToArray();

  private static VouchaApiClient Client(HttpMessageHandler handler) =>
      new(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });

  // What HttpClient throws when its own timeout elapses, with the caller's token still live.
  private sealed class TimeoutHandler : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken) =>
        throw new TaskCanceledException("timed out", new TimeoutException());
  }

  private sealed class GateHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
  {
    private TaskCompletionSource? gate;

    public void Hold() => gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Release() => gate?.SetResult();

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (gate is { } held) await held.Task.ConfigureAwait(false);
      return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
  }

  private sealed class AccountStore(string id) : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;

    public SessionSnapshot Current { get; private set; } = new(new User(id, id));

    public void SwitchTo(string next)
    {
      Current = new(new User(next, next));
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
    }

    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task SignOutAsync(CancellationToken cancellationToken = default)
    {
      Current = SessionSnapshot.Anonymous;
      SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
      return Task.CompletedTask;
    }
  }
}
