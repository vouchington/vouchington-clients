using System.Net;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityModmailNamesTests
{
  private static readonly (string? Subject, string? SubjectPath, string? Assignee, string? AssigneePath)[] Inbox =
  [
    ("User: testuser", "/user/testuser", "· Assigned to moderator", "/user/moderator"),
    ("Member", "/user/user-without-username", null, null),
    ("User: Deleted user", null, null, null),
    ("User: testuser", "/user/testuser", "· Assigned to Member", "/user/user-moderator-without-username"),
    ("User: testuser", "/user/testuser", "· Assigned to Deleted user", null),
    ("Anonymous request", null, null, null),
  ];

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task InboxNamesEveryCaseTheSameOnTheFirstAndLaterPages(bool onLaterPage)
  {
    var names = ApiFixtureLoader.LoadResponse("web.communities.modmail.names");
    RecordedResponse[] pages = onLaterPage
        ? [new(FirstOnly(names)), new(names)]
        : [new(names)];
    var (viewModel, _) = CreateViewModel(null, pages);
    await viewModel.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.Modmail, TestContext.Current.CancellationToken);
    if (onLaterPage) await viewModel.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);

    Assert.Equal(Inbox, viewModel.Moderation.Select(row => (
        (string?)row.Title,
        row.Modmail!.SubjectPath,
        Resolve(row.Modmail.Assignee?.Text),
        row.Modmail.Assignee?.ProfilePath)));
    Assert.All(viewModel.Moderation, row =>
    {
      Assert.Equal("Open", row.Subtitle);
      Assert.Equal($"/communities/community-1/modmail/{row.Id}", row.Modmail!.ThreadPath);
      Assert.Equal($"Thread {row.Id}", Resolve(row.Modmail.ThreadLabel));
    });
  }

  [Theory]
  [InlineData(false, "administrator", null, "Member: testuser", "/user/testuser")]
  [InlineData(false, null, null, "Test Community", null)]
  [InlineData(true, "administrator", "user-1", "Test Community", null)]
  [InlineData(true, null, "user-2", "Member: testuser", "/user/testuser")]
  public async Task ThreadHeaderDependsOnWhetherTheViewerIsModeratingOnThatRoute(
      bool memberRoute,
      string? role,
      string? viewerId,
      string expectedSubject,
      string? expectedPath)
  {
    var session = new TestSessionStore(new SessionSnapshot(new User(
        viewerId ?? "viewer",
        "viewer",
        Roles: role is null ? [] : [role],
        EmailAddress: "viewer@example.com",
        MembershipPlan: "free")));
    var (viewModel, handler) = CreateViewModel(
        session,
        new RecordedResponse(Messages),
        new RecordedResponse(ApiFixtureLoader.LoadResponse("web.communities.modmail-thread.default")));
    viewModel.IsMemberModmailRoute = memberRoute;

    await viewModel.LoadModmailThreadSurfaceAsync("community-1", "thread-1", TestContext.Current.CancellationToken);

    var header = Assert.IsType<CommunityModmailThreadHeader>(viewModel.ModmailThreadHeader);
    Assert.Equal(expectedSubject, Resolve(header.Subject.Text));
    Assert.Equal(expectedPath, header.Subject.ProfilePath);
    Assert.Equal("Assigned to: moderator", Resolve(header.Assignee?.Text));
    Assert.Equal("/api/v1/communities/community-1/modmail/thread-1", handler.Requests[^1].PathAndQuery);
  }

  [Fact]
  public async Task HeaderFailureKeepsTheMessages()
  {
    var (viewModel, _) = CreateViewModel(
        null,
        new RecordedResponse(Messages),
        new RecordedResponse("{}", HttpStatusCode.InternalServerError));

    await viewModel.LoadModmailThreadSurfaceAsync("community-1", "thread-1", TestContext.Current.CancellationToken);

    Assert.Null(viewModel.ModmailThreadHeader);
    Assert.False(viewModel.HasError);
    Assert.Equal("hello", Assert.Single(viewModel.Moderation).Detail);
  }

  private const string Messages = """
      {"results":[{"id":"message-1","conversation_id":"thread-1","body_text":"hello","created_by_id":"user-1","sender_username":"testuser","created_at":"2026-01-01T00:00:00Z"}],"page_info":{"has_next_page":false,"end_cursor":null,"start_cursor":null}}
      """;

  private static string? Resolve(UiText? text) =>
      text is { } value ? UiLocalization.English.Resolve(value) : null;

  private static string FirstOnly(string page)
  {
    var json = JsonNode.Parse(page)!;
    var results = json["results"]!.AsArray();
    while (results.Count > 1) results.RemoveAt(1);
    json["page_info"]!["has_next_page"] = true;
    json["page_info"]!["end_cursor"] = "later";
    return json.ToJsonString();
  }

  private static (CommunityDetailViewModel ViewModel, RecordingHandler Handler) CreateViewModel(
      ISessionStore? session,
      params RecordedResponse[] responses)
  {
    var handler = new RecordingHandler(
    [
      new(ApiFixtureLoader.LoadResponse("web.communities.show.default")),
      new(ApiFixtureLoader.LoadResponse("web.communities.members.default")),
      new(ApiFixtureLoader.LoadResponse("web.communities.posts.default")),
      new(ApiFixtureLoader.LoadResponse("web.communities.list-items.counts.default")),
      .. responses,
    ]);
    var service = new ApiCommunitiesService(new VouchaApiClient(new HttpClient(handler)
    {
      BaseAddress = new Uri("https://api.test"),
    }));
    return (new CommunityDetailViewModel(service, session), handler);
  }
}
