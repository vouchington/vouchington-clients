using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityPostReviewVersionTests
{
  private const string PostId = "00000000-0000-7000-8000-000000000902";
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Fact]
  public async Task ApprovingSendsTheVersionThatCameWithTheRowEvenAfterAReload()
  {
    var (handler, model) = await LoadAsync();
    var row = Assert.Single(model.ModerationRows);
    handler.Version = "second";
    await model.LoadModerationQueueAsync(Token);

    Assert.True(await model.ApprovePostAsync(row.PostId!, row.ReviewVersion, Token));

    Assert.Equal("""{"status":"approved","reason_code":"staff_approved","review_version":"first"}""", handler.Review);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  public async Task NothingIsSentForARowWithoutAVersion(string? version)
  {
    var (handler, model) = await LoadAsync(found => found.Version = version);
    var row = Assert.Single(model.ModerationRows);

    Assert.False(await model.ApprovePostAsync(row.PostId!, row.ReviewVersion, Token));

    Assert.Null(handler.Review);
  }

  [Theory]
  [InlineData(false, "COMMUNITY_POST_CONTENT_CHANGED", UiMessageKeyName.Changed)]
  [InlineData(true, "COMMUNITY_POST_CONTENT_CHANGED", UiMessageKeyName.NotRejected)]
  [InlineData(false, "CONFLICT", UiMessageKeyName.Decided)]
  [InlineData(true, "CONFLICT", UiMessageKeyName.Decided)]
  [InlineData(false, null, UiMessageKeyName.Decided)]
  [InlineData(true, null, UiMessageKeyName.Decided)]
  public async Task AChangedOrDecidedPostIsSaidAfterTheQueueIsReadAgain(bool reject, string? code, UiMessageKeyName message)
  {
    var (handler, model) = await LoadAsync();
    handler.RefusalStatus = HttpStatusCode.Conflict;
    handler.RefusalCode = code;
    var reads = handler.QueueReads;

    Assert.False(await ReviewAsync(model, reject));

    Assert.Equal(reads + 1, handler.QueueReads);
    Assert.Single(handler.Paths, path => path.EndsWith(PostId, StringComparison.Ordinal));
    Assert.Equal(Text(message), model.ErrorMessage);
    Assert.True(model.HasError);
  }

  [Theory]
  [InlineData(false, HttpStatusCode.Forbidden)]
  [InlineData(true, HttpStatusCode.UnprocessableEntity)]
  [InlineData(false, HttpStatusCode.InternalServerError)]
  public async Task AnyOtherRefusalKeepsItsOwnError(bool reject, HttpStatusCode status)
  {
    var (handler, model) = await LoadAsync();
    handler.RefusalStatus = status;

    Assert.False(await ReviewAsync(model, reject));

    Assert.Equal($"Vouchington API request failed with HTTP {(int)status}.", model.ErrorMessage);
  }

  private static Task<bool> ReviewAsync(CommunityDetailViewModel model, bool reject) => reject
      ? model.RejectPostAsync(PostId, CommunityPostRejection.ModeratorReason("Needs sources", "first"), Token)
      : model.ApprovePostAsync(PostId, "first", Token);

  [Fact]
  public async Task AWaitingLinkPostShowsItsDestinationWithAWayToOpenIt()
  {
    var (_, model) = await LoadAsync(found => found.Link = "https://example.com/story");

    Assert.Equal("https://example.com/story", Assert.Single(model.ModerationRows).LinkDestination);
    var summary = Assert.Single(model.Moderation, row => row.Id == PostId);
    Assert.Equal("https://example.com/story", summary.LinkDestination);
    Assert.Equal(new Uri("https://example.com/story"), summary.EmbedPreview?.SourceUrl);
  }

  [Fact]
  public async Task AnAddressTheAppDoesNotOpenIsShownWithoutAWayToOpenIt()
  {
    var (_, model) = await LoadAsync(found => found.Link = "http://example.com/story");

    var summary = Assert.Single(model.Moderation, row => row.Id == PostId);
    Assert.Equal("http://example.com/story", summary.LinkDestination);
    Assert.Null(summary.EmbedPreview?.SourceUrl);
  }

  [Fact]
  public async Task APostWithoutALinkShowsNoDestination()
  {
    var (_, model) = await LoadAsync();

    Assert.Null(Assert.Single(model.ModerationRows).LinkDestination);
  }

  [Fact]
  public async Task EachQueuePageIsOneRequestAndNoPendingPostsAreRead()
  {
    var (handler, model) = await LoadAsync(found =>
    {
      found.Link = "https://example.com/first";
      found.NextCursor = "next";
    });
    Assert.Equal(1, handler.QueueReads);
    handler.NextCursor = null;
    handler.EntryId = "00000000-0000-7000-8000-000000000912";
    handler.Link = "https://example.com/later";
    var requests = handler.Paths.Count;

    await model.LoadMoreCommunityListAsync(Token);

    Assert.Single(handler.Paths.Skip(requests));
    Assert.Equal(
        ["https://example.com/first", "https://example.com/later"],
        model.ModerationRows.Select(row => row.LinkDestination));
    Assert.DoesNotContain(handler.Paths, path => path.EndsWith("/posts/pending", StringComparison.Ordinal));
  }

  [Fact]
  public async Task AReloadShowsTheDestinationOfTheVersionItWillApprove()
  {
    var (handler, model) = await LoadAsync(found => found.Link = "https://example.com/first");
    handler.Version = "second";
    handler.Link = "https://example.com/second";

    await model.LoadModerationQueueAsync(Token);

    var row = Assert.Single(model.ModerationRows);
    Assert.Equal(("second", "https://example.com/second"), (row.ReviewVersion, row.LinkDestination));
  }

  [Fact]
  public async Task AConflictReloadShowsTheDestinationOfTheNewVersion()
  {
    var (handler, model) = await LoadAsync(found => found.Link = "https://example.com/first");
    handler.RefusalStatus = HttpStatusCode.Conflict;
    handler.RefusalCode = "COMMUNITY_POST_CONTENT_CHANGED";
    handler.Version = "second";
    handler.Link = "https://example.com/second";

    Assert.False(await model.ApprovePostAsync(PostId, "first", Token));

    var row = Assert.Single(model.ModerationRows);
    Assert.Equal(("second", "https://example.com/second"), (row.ReviewVersion, row.LinkDestination));
    Assert.DoesNotContain(handler.Paths, path => path.EndsWith("/posts/pending", StringComparison.Ordinal));
  }

  [Theory]
  [InlineData("link_url")]
  [InlineData("review_version")]
  public void AnEntryWithoutARequiredNullableKeyIsRejected(string key)
  {
    var queue = JsonNode.Parse(QueueHandler.Fixture("native.communities.moderation-queue.held.default"))!;
    Assert.True(queue["entries"]![0]!.AsObject().Remove(key));

    Assert.Throws<JsonException>(() =>
        JsonSerializer.Deserialize<CommunityModerationQueueResponse>(queue.ToJsonString(), VouchaApiJson.Options));
  }

  public enum UiMessageKeyName
  {
    Changed,
    NotRejected,
    Decided,
  }

  private static string Text(UiMessageKeyName name) => UiLocalization.English.Localize(name switch
  {
    UiMessageKeyName.Changed => UiMessageKey.ExtractedCommunitiesModQueuePostChangedReviewAgain5b2e9d14,
    UiMessageKeyName.NotRejected => UiMessageKey.ModerationRejectPostChangedNotRejected,
    _ => UiMessageKey.NativeCommunitiesPostAlreadyDecided,
  });

  private static async Task<(QueueHandler Handler, CommunityDetailViewModel Model)> LoadAsync(
      Action<QueueHandler>? arrange = null)
  {
    var handler = new QueueHandler();
    arrange?.Invoke(handler);
    var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new CommunityDetailViewModel(
        new ApiCommunitiesService(new VouchaApiClient(http)),
        new TestSessionStore(SessionSnapshotForTests.Authenticated));
    await model.LoadSurfaceAsync("test-community", CommunityDetailSurfaceSection.Moderation, Token);
    return (handler, model);
  }

  private sealed class QueueHandler : HttpMessageHandler
  {
    public string? Version { get; set; } = "first";
    public string? NextCursor { get; set; }
    public string EntryId { get; set; } = PostId;
    public List<string> Paths { get; } = [];
    public string? Link { get; set; }
    public HttpStatusCode? RefusalStatus { get; set; }
    public string? RefusalCode { get; set; }
    public string? Review { get; private set; }
    public int QueueReads { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var path = request.RequestUri!.AbsolutePath;
      Paths.Add(path);
      if (request.Method == HttpMethod.Patch)
      {
        Review = await request.Content!.ReadAsStringAsync(cancellationToken);
        if (RefusalStatus is not { } status) return new HttpResponseMessage(HttpStatusCode.NoContent);
        return Json(RefusalCode is null ? "{}" : $$"""{"code":"{{RefusalCode}}"}""", status);
      }

      if (path.EndsWith("/moderation-queue", StringComparison.Ordinal))
      {
        QueueReads++;
        var queue = JsonNode.Parse(Fixture("native.communities.moderation-queue.held.default"))!;
        var entry = queue["entries"]![0]!;
        entry["id"] = EntryId;
        entry["entity_id"] = EntryId;
        entry["review_version"] = Version;
        entry["link_url"] = Link;
        queue["page_info"]!["end_cursor"] = NextCursor;
        queue["page_info"]!["has_next_page"] = NextCursor is not null;
        return Json(queue.ToJsonString());
      }

      return Json(Fixture(path.Split('/').Last() switch
      {
        "test-community" => "web.communities.show.default",
        "members" => "web.communities.members.default",
        "posts" => "web.communities.posts.default",
        "counts" => "web.communities.list-items.counts.default",
        "moderator-stats" => "web.communities.moderator-stats.default",
        "pending" => "native.community.pending-reports.paginated",
        _ => throw new InvalidOperationException($"Unexpected request {path}"),
      }));
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    public static string Fixture(string id)
    {
      var manifest = JsonNode.Parse(File.ReadAllText(ContractPaths.ApiFixture("manifest.json")))!;
      var file = manifest["fixtures"]!.AsArray()
          .Single(entry => entry!["id"]!.GetValue<string>() == id)!["bodyFile"]!.GetValue<string>();
      return File.ReadAllText(ContractPaths.ApiFixture(file));
    }
  }
}
