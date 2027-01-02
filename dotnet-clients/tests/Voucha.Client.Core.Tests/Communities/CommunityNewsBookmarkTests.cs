using System.Net;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityNewsBookmarkTests
{
  [Theory]
  [InlineData("follow", "proxy_follow")]
  [InlineData("mute", "proxy_mute")]
  public async Task ApplicantsCanUndoNewsPreferencesAndMustReloadAfterAnUncertainWrite(string list, string predicate)
  {
    var detail = JsonNode.Parse(ApiFixtureLoader.LoadResponse("web.communities.show.default"))!;
    detail["has_pending_application"] = true;
    detail["community"]!["list_type"] = list;
    var body = detail.ToJsonString();
    using var handler = new RecordingHandler([
      new(body), new("""{"bookmarks":{}}"""),
      new("", HttpStatusCode.NoContent), new("", HttpStatusCode.NoContent),
      new("{}", HttpStatusCode.ServiceUnavailable), new(body), new("{}", HttpStatusCode.Forbidden),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)),
        new TestSessionStore(SessionSnapshotForTests.Authenticated));
    var token = TestContext.Current.CancellationToken;
    await model.LoadAsync("test-community", token);
    Assert.True(model.HasPendingApplication);
    Assert.False(model.CanJoin);
    var initial = Assert.IsType<string>(model.NewsAction);
    Assert.True(await model.ToggleNewsAsync(token));
    Assert.NotEqual(initial, model.NewsAction);
    Assert.True(await model.ToggleNewsAsync(token));
    Assert.Equal(initial, model.NewsAction);
    Assert.False(await model.ToggleNewsAsync(token));
    Assert.Null(model.NewsAction);
    Assert.False(await model.ToggleNewsAsync(token));
    Assert.Equal(5, handler.Requests.Count);
    Assert.Equal("/api/v1/bookmarks/community/community-1", handler.Requests[1].PathAndQuery);
    Assert.Equal([HttpMethod.Put, HttpMethod.Delete, HttpMethod.Put], handler.Requests.Skip(2).Select(request => request.Method));
    Assert.All(handler.Requests.Skip(2), request =>
        Assert.Equal($"/api/v1/bookmarks/community/community-1/{predicate}", request.PathAndQuery));
    await model.LoadAsync("test-community", token);
    Assert.Null(model.NewsAction);
    Assert.False(model.CanChangeNews);
    Assert.Equal(7, handler.Requests.Count);
  }
}
