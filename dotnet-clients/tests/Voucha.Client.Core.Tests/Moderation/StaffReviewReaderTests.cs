using System.Net;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Moderation;

public sealed class StaffReviewReaderTests
{
  private const string UserId = "00000000-0000-7000-8000-000000000911";
  private const string LastId = "00000000-0000-7000-8000-000000000910";
  private static JsonNode Notes() => JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.mod-notes.default"))!;
  private static JsonNode Notices() => JsonNode.Parse(ApiFixtureLoader.LoadResponse("web.copyright.staff-queue.default"))!;
  private static HttpClient Http(HttpMessageHandler handler) => new(handler) { BaseAddress = new Uri("https://api.test") };

  [Fact]
  public async Task NotesUseTheLastUnfilteredIdAndKeepThePageOnTransientFailure()
  {
    var notes = Notes();
    notes["page_info"]!["has_next_page"] = true;
    notes["notes"]![1]!["deleted_at"] = "2026-06-02T12:00:00Z";
    var end = Notes();
    end["notes"]![1]!["id"] = "00000000-0000-7000-8000-000000000909";
    using var handler = new RecordingHandler([new(notes.ToJsonString()), new("{}", HttpStatusCode.ServiceUnavailable),
        new(end.ToJsonString())]);
    using var http = Http(handler);
    var model = Reader(http, UserId);
    var token = TestContext.Current.CancellationToken;
    await model.LoadMoreAsync(token);
    Assert.Equal("moderator", Assert.Single(model.Rows).Username);
    Assert.True(model.HasMore);
    await model.LoadMoreAsync(token);
    Assert.True(model.Failed);
    Assert.Single(model.Rows);
    await model.LoadMoreAsync(token);
    Assert.False(model.Failed);
    Assert.False(model.HasMore);
    Assert.Equal(2, model.Rows.Count);
    Assert.Equal($"/api/v1/users/{UserId}/mod-notes?limit=20", handler.Requests[0].PathAndQuery);
    Assert.Contains($"after={LastId}", handler.Requests[1].PathAndQuery, StringComparison.Ordinal);
    Assert.Equal(handler.Requests[1], handler.Requests[2]);
    Assert.All(handler.Requests, request => Assert.Equal(HttpMethod.Get, request.Method));
  }

  [Fact]
  public async Task NoMatchesOnFirstPageStillFollowsTheOpaqueNoticeCursor()
  {
    var notices = Notices();
    notices["copyright_notices"]!.AsArray().RemoveAt(1);
    notices["page_info"]!["end_cursor"] = "A+/=";
    var second = Notices();
    second["copyright_notices"]![1]!["staydown_matches_has_more"] = true;
    using var handler = new RecordingHandler([new(notices.ToJsonString()), new(second.ToJsonString()),
        new("{}", HttpStatusCode.Forbidden)]);
    using var http = Http(handler);
    var model = Reader(http, null);
    await model.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.Equal(2, model.Rows.Count);
    Assert.True(model.Clipped);
    Assert.Equal("/api/v1/copyright-notices/review-queue?limit=20", handler.Requests[0].PathAndQuery);
    Assert.Contains("after=A%2B%2F%3D", handler.Requests[1].PathAndQuery, StringComparison.Ordinal);
    await model.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.True(model.Denied);
    Assert.Empty(model.Rows);
    Assert.False(model.Clipped);
    Assert.False(model.HasMore);
    await model.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.Equal(3, handler.Requests.Count);
  }

  [Fact]
  public async Task MissingDeletionStateWithholdsThePageUntilAnExplicitNullIsReturned()
  {
    var malformed = Notes();
    malformed["notes"]![0]!.AsObject().Remove("deleted_at");
    using var handler = new RecordingHandler([new(malformed.ToJsonString()), new(Notes().ToJsonString())]);
    using var http = Http(handler);
    var reader = Reader(http, UserId);
    await reader.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.Empty(reader.Rows);
    Assert.True(reader.Failed);
    await reader.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.False(reader.Failed);
    Assert.Equal(2, reader.Rows.Count);
    Assert.Equal(handler.Requests[0], handler.Requests[1]);
  }

  [Theory]
  [InlineData(true, "author_is_deleted")]
  [InlineData(false, "uploaded_by_is_deleted")]
  [InlineData(true, "has_next_page")]
  [InlineData(false, "has_next_page")]
  [InlineData(false, "staydown_matches_has_more")]
  public async Task MissingStaffFlagsWithholdTheWholePageUntilRetry(bool notes, string key)
  {
    var payload = notes ? Notes() : Notices();
    var notice = payload["copyright_notices"]?[1];
    var owner = key switch
    {
      "author_is_deleted" => payload["notes"]![0],
      "uploaded_by_is_deleted" => notice!["staydown_matches"]![0],
      "staydown_matches_has_more" => notice,
      _ => payload["page_info"],
    };
    if (key.EndsWith("_is_deleted", StringComparison.Ordinal))
      Assert.False(string.IsNullOrWhiteSpace(owner![notes ? "author_username" : "uploaded_by_username"]!.GetValue<string>()));
    Assert.True(owner!.AsObject().Remove(key));
    using var handler = new RecordingHandler([new(payload.ToJsonString()), new((notes ? Notes() : Notices()).ToJsonString())]);
    using var http = Http(handler);
    var reader = Reader(http, notes ? UserId : null);
    await reader.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.Empty(reader.Rows);
    Assert.True(reader.Failed);
    Assert.False(reader.Clipped);
    await reader.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.False(reader.Failed);
    Assert.Equal(2, reader.Rows.Count);
    Assert.Equal(handler.Requests[0], handler.Requests[1]);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ExplicitNullDeletionFlagIsStillACompletePage(bool notes)
  {
    var page = notes ? Notes() : Notices();
    var actor = notes ? page["notes"]![0]! : page["copyright_notices"]![1]!["staydown_matches"]![0]!;
    actor[notes ? "author_is_deleted" : "uploaded_by_is_deleted"] = null;
    using var handler = new RecordingHandler(page.ToJsonString());
    using var http = Http(handler);
    var reader = Reader(http, notes ? UserId : null);
    await reader.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.False(reader.Failed);
    Assert.Equal(2, reader.Rows.Count);
    Assert.Null(reader.Rows[0].Deleted);
  }

  [Fact]
  public void NonStaffPagesStillAcceptHasMoreWithoutHasNextPage()
  {
    var page = System.Text.Json.JsonSerializer.Deserialize<PageInfo>("""{"has_more":true}""", VouchaApiJson.Options);
    Assert.True(page!.HasMorePages);
  }

  [Fact]
  public async Task ForeignNotesAndMissingContinuationAreNotPartiallyDisplayed()
  {
    var notes = Notes();
    notes["notes"]![1]!["target_user_id"] = "another";
    using var handler = new RecordingHandler([new(notes.ToJsonString()),
        new("""{"notes":[],"page_info":{"has_next_page":true}}"""), new(Notes().ToJsonString())]);
    using var http = Http(handler);
    var reader = Reader(http, UserId);
    for (var index = 0; index < 2; index++)
    {
      await reader.LoadMoreAsync(TestContext.Current.CancellationToken);
      Assert.Empty(reader.Rows);
      Assert.True(reader.Failed);
    }
    await reader.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.Equal(2, reader.Rows.Count);
  }

  [Theory]
  [InlineData("administrator", true)]
  [InlineData("moderator", true)]
  [InlineData("community_moderator", false)]
  [InlineData("user", false)]
  public async Task OnlyTheBoundStaffSessionCanRead(string role, bool allowed)
  {
    using var handler = new RecordingHandler(Notes().ToJsonString());
    using var http = Http(handler);
    var sessions = new Session { Current = new(new User("staff", "name", Roles: [role])) };
    var reader = Reader(http, UserId, sessions);
    await reader.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.Equal(allowed, reader.Rows.Count != 0);
    reader.Clear();
    sessions.Current = new(new User("staff", "name", Roles: ["administrator"], StaffMfaRequired: true));
    await reader.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.Empty(reader.Rows);
    sessions.Current = new SessionSnapshot(new User("staff", "name", Roles: ["moderator"])) { NativeSessionEpoch = 2 };
    await reader.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.Empty(reader.Rows);
    Assert.Equal(allowed ? 1 : 0, handler.Requests.Count);
  }

  [Fact]
  public async Task AStaffChangeDuringTheReadDiscardsTheResponse()
  {
    using var handler = new HeldRead();
    using var http = Http(handler);
    var sessions = new Session();
    var reader = Reader(http, UserId, sessions);
    var pending = reader.LoadMoreAsync(TestContext.Current.CancellationToken);
    await handler.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
    await reader.LoadMoreAsync(TestContext.Current.CancellationToken);
    sessions.Current = new(new User("other", "name", Roles: ["moderator"]));
    handler.Release.SetResult();
    await pending;
    Assert.Empty(reader.Rows);
    sessions.Current = new(new User("staff", "name", Roles: ["moderator"]));
    Assert.Empty(reader.Rows);
    Assert.Equal(1, handler.Count);
  }

  private static StaffReviewReader Reader(HttpClient http, string? target, Session? sessions = null) =>
      new(new StaffReviewAccess(new VouchaApiClient(http), sessions ?? new Session(), "staff"), target);

  private sealed class HeldRead : HttpMessageHandler
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Count { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Count++;
      if (Count != 1) throw new InvalidOperationException("Concurrent staff request");
      Started.TrySetResult();
      await Release.Task.WaitAsync(cancellationToken);
      return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Notes().ToJsonString()) };
    }
  }

  private sealed class Session : ISessionStore
  {
    public SessionSnapshot Current { get; set; } = new(new User("staff", "name", Roles: ["moderator"]));
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
