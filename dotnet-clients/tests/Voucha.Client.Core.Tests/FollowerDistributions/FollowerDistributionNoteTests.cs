using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.FollowerDistributions;
using Voucha.Client.Core.Localization;
using Xunit;
using Recorder = Voucha.Client.Core.Tests.Api.RecordingHandler;

namespace Voucha.Client.Core.Tests.FollowerDistributions;

public sealed partial class FollowerDistributionViewModelTests
{
  private const string Accepted = """{"status":"accepted","distribution_id":"01900000-0000-7000-8000-000000000501"}""";
  private const string Limits = """{"follower_distribution_note_max":3,"follower_distribution_recipients_max":2}""";
  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Theory]
  [InlineData(FollowerDistributionTargetKind.Post, "posts")]
  [InlineData(FollowerDistributionTargetKind.RssFeedItem, "rss-feed-items")]
  public async Task QuickShareHasNoBodyAndCanWithdrawOnlyItsOwnReceipt(FollowerDistributionTargetKind kind, string route)
  {
    var handler = new Recorder([new(Accepted, HttpStatusCode.Accepted), new("", HttpStatusCode.NoContent)]);
    using var state = new FollowerDistributionViewModel(new Friends(), Client(new OwnerIdentity(handler)), kind, "target", new DistributionSession());
    await state.CheckAudienceAsync(Token);
    Assert.Equal(UiMessageKey.NativeSwiftSettingsFollowers, state.ProfileAudience);
    Assert.False(await state.WithdrawAsync(Token));
    Assert.True(await state.ShareAsync(Token));
    Assert.False(await state.ShareAsync(Token));
    Assert.True(await state.WithdrawAsync(Token));
    Assert.False(await state.WithdrawAsync(Token));
    Assert.Collection(handler.Requests,
        share =>
        {
          Assert.Equal(HttpMethod.Post, share.Method);
          Assert.Equal($"/api/v1/{route}/target/shares", share.PathAndQuery);
          Assert.Null(share.Body);
        },
        delete =>
        {
          Assert.Equal(HttpMethod.Delete, delete.Method);
          Assert.Equal("/api/v1/shares/01900000-0000-7000-8000-000000000501", delete.PathAndQuery);
        });
  }

  [Theory]
  [InlineData(FollowerDistributionTargetKind.Post, true, false)]
  [InlineData(FollowerDistributionTargetKind.RssFeedItem, true, false)]
  [InlineData(FollowerDistributionTargetKind.Post, false, true)]
  [InlineData(FollowerDistributionTargetKind.RssFeedItem, false, false)]
  public async Task NotesRespectRuntimeUnicodeLimitAndKeepDraftAfterModerationRefusal(
      FollowerDistributionTargetKind kind, bool share, bool selected)
  {
    var handler = new Recorder([new(Limits), new("""{"code":"INVALID_INPUT"}""", HttpStatusCode.BadRequest), new(Accepted)]);
    using var state = new FollowerDistributionViewModel(new Friends(), Client(new OwnerIdentity(handler)), kind, "target", new DistributionSession());
    if (share) await state.CheckAudienceAsync(Token);
    Task<bool> Send() => share ? state.ShareAsync(Token) : state.SubmitAsync(Token);
    state.Note = "🦊";
    Assert.False(await Send());
    await state.LoadRecipientLimitAsync(Token);
    Assert.Equal(3, state.NoteLimit);
    if (selected)
    {
      state.SetAudience(true);
      state.ToggleSelection("01900000-0000-7000-8000-000000000001");
    }
    state.Note = "abcd";
    Assert.False(await Send());
    Assert.Single(handler.Requests);
    state.Note = " bad ";
    Assert.False(await Send());
    Assert.Equal(" bad ", state.Note);
    Assert.False(state.CanWithdraw);
    state.Note = " 🦊xy ";
    Assert.True(await Send());
    Assert.Null(state.Note);
    Assert.Equal(share, state.CanWithdraw);
    var route = kind == FollowerDistributionTargetKind.Post ? "posts" : "rss-feed-items";
    var action = share ? "shares" : "sends";
    Assert.Equal($"/api/v1/{route}/target/{action}", handler.PathAndQuery);
    using var body = JsonDocument.Parse(handler.RequestBody!);
    Assert.Equal("🦊xy", body.RootElement.GetProperty("note").GetString());
    if (!share)
      Assert.Equal(selected ? "selected_followers" : "all_followers", body.RootElement.GetProperty("audience").GetString());
    Assert.Equal(selected, body.RootElement.TryGetProperty("recipient_user_ids", out _));
  }

  [Fact]
  public async Task SessionAudienceAndTargetChangesFenceSubmissionsAndWithdrawal()
  {
    var session = new DistributionSession();
    var handler = new Recorder([new(Accepted), new("", HttpStatusCode.Forbidden)]);
    using var state = new FollowerDistributionViewModel(new Friends(), Client(new OwnerIdentity(handler)), FollowerDistributionTargetKind.Post, "target", session);
    await state.CheckAudienceAsync(Token);
    var original = session.Current;
    session.Current = new(new User("owner", "name", SharesVisibility: "everyone"));
    Assert.False(await state.ShareAsync(Token));
    session.Current = original;
    Assert.True(await state.ShareAsync(Token));
    Assert.False(await state.WithdrawAsync(Token));
    Assert.True(state.CanWithdraw);
    session.Current = original with { NativeSessionEpoch = original.NativeSessionEpoch + 1 };
    Assert.False(await state.WithdrawAsync(Token));
    state.ReplaceContext("other", FollowerDistributionTargetKind.RssFeedItem, "next");
    Assert.False(state.CanWithdraw);
    Assert.False(await state.SubmitAsync(Token));
    session.Current = SessionSnapshot.Anonymous;
    Assert.False(await state.ShareAsync(Token));
    Assert.Equal(2, handler.Requests.Count);
  }

  [Fact]
  public async Task LateReceiptCannotWithdrawAfterReset()
  {
    var handler = new GatedHandler(Accepted);
    using var state = new FollowerDistributionViewModel(new Friends(), Client(new OwnerIdentity(handler)), FollowerDistributionTargetKind.Post, "target", new DistributionSession());
    await state.CheckAudienceAsync(Token);
    var share = state.ShareAsync(Token);
    await handler.Requested.Task.WaitAsync(Token);
    Assert.False(await state.SubmitAsync(Token));
    Assert.False(await state.ShareAsync(Token));
    state.Reset("other");
    handler.Release.SetResult();
    Assert.False(await share);
    Assert.False(state.CanWithdraw);
  }

  [Fact]
  public async Task MissingAudienceAllowsOnlySendAndBadReceiptCannotBeDeleted()
  {
    var session = new DistributionSession { Current = new(new User("owner", "name")) };
    using var handler = new Api.RecordingHandler([
        new("""{"identity":{"id":"owner","username":"name"}}"""),
        new("""{"status":"accepted","distribution_id":"invalid"}"""),
    ]);
    using var state = new FollowerDistributionViewModel(new Friends(), Client(handler), FollowerDistributionTargetKind.Post, "target", session);
    await state.CheckAudienceAsync(Token);
    Assert.Null(state.ProfileAudience);
    Assert.False(await state.ShareAsync(Token));
    Assert.True(state.CanSubmit);
    Assert.False(await state.SubmitAsync(Token));
    Assert.IsType<InvalidDataException>(state.Error);
    Assert.Equal(["/api/v1/my/identity", "/api/v1/posts/target/sends"], handler.Requests.Select(request => request.PathAndQuery));
    Assert.False(state.CanWithdraw);
  }

  private sealed class OwnerIdentity(HttpMessageHandler handler) : DelegatingHandler(handler)
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        request.RequestUri!.AbsolutePath == "/api/v1/my/identity"
            ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
              Content = new StringContent("""{"identity":{"id":"owner","username":"name","shares_visibility":"followers"}}"""),
            })
            : base.SendAsync(request, cancellationToken);
  }

  private sealed class DistributionSession : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; set; } = new(new User("owner", "name", SharesVisibility: "followers"));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
