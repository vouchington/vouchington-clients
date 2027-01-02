using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
  [Theory]
  [InlineData("follow", "proxy_follow", "Follow community news", "Following community news", false)]
  [InlineData("mute", "proxy_mute", "Mute community news", "Community news muted", false)]
  [InlineData("follow", "proxy_follow", "Follow community news", "Following community news", true)]
  [InlineData("mute", "proxy_mute", "Mute community news", "Community news muted", true)]
  public async Task CommunityNewsActionsAreIndependentOfJoining(string list, string predicate, string off, string on, bool applying)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var handler = new CommunityNewsHandler(list) { Applying = applying };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new MutableStaffSessionStore();
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), session);
    var page = new CommunityDetailPage(model, session);
    var token = TestContext.Current.CancellationToken;
    await model.LoadAsync("test-community", token);
    var button = Assert.Single(VisualTreeElements.Descendants<Button>(page), x => x.AutomationId == "community-news-action");
    Assert.True(button.IsVisible);
    Assert.Equal(off, button.Text);
    Assert.True(await model.ToggleNewsAsync(token));
    Assert.Equal(on, button.Text);
    Assert.True(await model.ToggleNewsAsync(token));
    Assert.Equal(off, button.Text);
    Assert.Null(model.Membership);
    Assert.Equal(applying, model.HasPendingApplication);
    Assert.Equal(["GET /api/v1/bookmarks/community/community-1", $"PUT /api/v1/bookmarks/community/community-1/{predicate}",
        $"DELETE /api/v1/bookmarks/community/community-1/{predicate}"], handler.Actions);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ReloadReadsTheBookmarkOnlyAfterThePreviousWriteSettles(bool accepted)
  {
    using var handler = new CommunityNewsHandler("follow") { Pending = new(TaskCreationOptions.RunContinuationsAsynchronously) };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new MutableStaffSessionStore());
    var token = TestContext.Current.CancellationToken;
    await model.LoadAsync("test-community", token);
    var save = model.ToggleNewsAsync(token);
    var reload = model.LoadAsync("test-community", token);
    Assert.Equal(2, handler.Actions.Count);
    Assert.False(model.CanChangeNews);
    handler.Following = accepted;
    if (accepted) handler.Pending.SetResult(new HttpResponseMessage(HttpStatusCode.NoContent));
    else handler.Pending.SetException(new UnauthorizedAccessException());
    Assert.False(await save);
    await reload;
    Assert.Equal(3, handler.Actions.Count);
    Assert.Equal(accepted ? "Following community news" : "Follow community news", model.NewsAction);
    Assert.True(model.CanChangeNews);
  }

  [Fact]
  public async Task ChangedViewerCannotApplyThePreviousNewsAction()
  {
    using var handler = new CommunityNewsHandler("follow") { Pending = new(TaskCreationOptions.RunContinuationsAsynchronously) };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new MutableStaffSessionStore();
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), session);
    var token = TestContext.Current.CancellationToken;
    await model.LoadAsync("test-community", token);
    var save = model.ToggleNewsAsync(token);
    Assert.False(await model.ToggleNewsAsync(token));
    session.SetCurrentWithoutNotification(SessionSnapshot.Anonymous);
    handler.Pending.SetResult(new HttpResponseMessage(HttpStatusCode.NoContent));
    Assert.False(await save);
    Assert.Null(model.NewsAction);
    Assert.Equal(2, handler.Actions.Count);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("follow")]
  public async Task MissingListOrForbiddenBookmarkHidesNewsAction(string? list)
  {
    using var handler = new CommunityNewsHandler(list) { Forbidden = true };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new CommunityDetailViewModel(new ApiCommunitiesService(new VouchaApiClient(http)), new MutableStaffSessionStore());
    await model.LoadAsync("test-community", TestContext.Current.CancellationToken);
    Assert.Null(model.NewsAction);
    Assert.False(model.HasError);
    Assert.Equal(list is null ? 0 : 1, handler.Actions.Count);
  }

  private sealed class CommunityNewsHandler(string? list) : HttpMessageHandler
  {
    public List<string> Actions { get; } = [];
    public bool Following { get; set; }
    public bool Forbidden { get; init; }
    public bool Applying { get; init; }
    public TaskCompletionSource<HttpResponseMessage>? Pending { get; init; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var path = request.RequestUri!.AbsolutePath;
      if (path.StartsWith("/api/v1/bookmarks/", StringComparison.Ordinal))
      {
        Actions.Add($"{request.Method} {path}");
        if (Forbidden) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
        if (request.Method != HttpMethod.Get) return Pending?.Task ?? Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        return Json(Following ? """{"bookmarks":{"proxy_follow":true}}""" : """{"bookmarks":{}}""");
      }
      if (path.EndsWith("/members", StringComparison.Ordinal)) return Json(Fixture("web.communities.members.default"));
      if (path.EndsWith("/posts", StringComparison.Ordinal)) return Json(Fixture("web.communities.posts.default"));
      if (path.EndsWith("/counts", StringComparison.Ordinal)) return Json(Fixture("web.communities.list-items.counts.default"));
      var detail = JsonNode.Parse(Fixture("web.communities.show.default"))!;
      detail["has_pending_application"] = Applying;
      detail["community"]!["list_type"] = list;
      return Json(detail.ToJsonString());
    }

    private static Task<HttpResponseMessage> Json(string body) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
  }
}
