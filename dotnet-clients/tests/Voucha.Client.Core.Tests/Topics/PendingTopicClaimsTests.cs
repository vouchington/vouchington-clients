using System.Net;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Topics;
using Xunit;

namespace Voucha.Client.Core.Tests.Topics;

public sealed class PendingTopicClaimsTests
{
  [Fact]
  public async Task FailedContinuationKeepsClaimsAndCursorUntilTheAdministratorChanges()
  {
    var first = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.moderation.topic-claims.pending"))!;
    first["page_info"] = new JsonObject { ["end_cursor"] = "a+b/c=", ["has_next_page"] = true };
    var next = first.DeepClone();
    next["page_info"] = null;
    var extra = first["claims"]![0]!.DeepClone();
    extra["id"] = "second";
    next["claims"]!.AsArray().Add(extra);
    using var handler = new RecordingHandler([
        new(first.ToJsonString()), new("{}", HttpStatusCode.BadGateway), new(next.ToJsonString())]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new Session();
    var model = new PendingTopicClaimsViewModel(new VouchaApiClient(http), session);
    var token = TestContext.Current.CancellationToken;
    await model.LoadMoreAsync(token);
    Assert.Equal("Example topic", Assert.Single(model.Claims).TopicName);
    Assert.True(model.HasMore);
    await model.LoadMoreAsync(token);
    Assert.True(model.HasError);
    Assert.Single(model.Claims);
    await model.LoadMoreAsync(token);
    Assert.Equal(2, model.Claims.Count);
    Assert.Equal("second", model.Claims.Last().Id);
    Assert.False(model.HasMore);
    Assert.False(model.HasError);
    Assert.Equal("/api/v1/admin/topic-claims?after=a%2Bb%2Fc%3D", handler.Requests[1].PathAndQuery);
    Assert.Equal(handler.Requests[1], handler.Requests[2]);
    session.Current = new(new User("viewer", "member"));
    await model.LoadMoreAsync(token);
    Assert.Empty(model.Claims);
    Assert.Equal(3, handler.Requests.Count);
  }

  private sealed class Session : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; set; } = new(new User("viewer", "staff", Roles: ["administrator"]));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
