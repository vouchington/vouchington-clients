using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.FollowerDistributions;
using Voucha.Client.Core.Localization;
using Xunit;
using Recorder = Voucha.Client.Core.Tests.Api.RecordingHandler;

namespace Voucha.Client.Core.Tests.FollowerDistributions;

public sealed partial class FollowerDistributionViewModelTests
{
  private const string Everyone = """{"identity":{"id":"owner","username":"name","shares_visibility":"everyone"}}""";
  private const string Followers = """{"identity":{"id":"owner","username":"name","shares_visibility":"followers"}}""";

  [Theory]
  [InlineData(FollowerDistributionTargetKind.Post)]
  [InlineData(FollowerDistributionTargetKind.RssFeedItem)]
  public async Task ShareRequiresConfirmationOfTheLatestServerAudience(FollowerDistributionTargetKind kind)
  {
    using var handler = new Recorder([new(Followers), new(Everyone), new(Everyone), new(Accepted)]);
    using var model = new FollowerDistributionViewModel(new Friends(), Client(handler), kind, "target", new DistributionSession());
    Assert.False(model.CanShare);
    Assert.False(await model.ShareAsync(Token));
    Assert.Empty(handler.Requests);
    await model.CheckAudienceAsync(Token);
    Assert.Equal(UiMessageKey.NativeSwiftSettingsFollowers, model.ProfileAudience);
    Assert.False(await model.ShareAsync(Token));
    Assert.Equal(UiMessageKey.NativeSwiftSettingsEveryone, model.ProfileAudience);
    Assert.Equal(2, handler.Requests.Count);
    Assert.All(handler.Requests, request => Assert.Equal("/api/v1/my/identity", request.PathAndQuery));
    Assert.True(await model.ShareAsync(Token));
    Assert.Equal([HttpMethod.Get, HttpMethod.Get, HttpMethod.Get, HttpMethod.Post], handler.Requests.Select(r => r.Method));
  }

  [Theory]
  [InlineData("""{"identity":{"id":"owner","username":"name","shares_visibility":"unknown"}}""")]
  [InlineData("""{"identity":{"id":"other","username":"name","shares_visibility":"everyone"}}""")]
  [InlineData("""{"identity":{"id":"owner","username":"name","suspended_at":"2026-01-01T00:00:00Z","shares_visibility":"everyone"}}""")]
  [InlineData("""{"identity":null}""")]
  public async Task InvalidIdentityCannotAuthorizeSharing(string identity)
  {
    using var handler = new Recorder([new(Followers), new(identity)]);
    using var model = new FollowerDistributionViewModel(new Friends(), Client(handler),
        FollowerDistributionTargetKind.Post, "target", new DistributionSession());
    await model.CheckAudienceAsync(Token);
    Assert.False(await model.ShareAsync(Token));
    Assert.Null(model.ProfileAudience);
    Assert.False(model.CanShare);
    Assert.True(model.CanSubmit);
    Assert.All(handler.Requests, request => Assert.Equal(HttpMethod.Get, request.Method));
  }

  [Fact]
  public async Task AccountChangeDuringLookupDiscardsTheResponseAndBlocksDuplicateChecks()
  {
    var session = new DistributionSession();
    using var handler = new GatedHandler(Everyone);
    using var model = new FollowerDistributionViewModel(new Friends(), Client(handler),
        FollowerDistributionTargetKind.Post, "target", session);
    var pending = model.CheckAudienceAsync(Token);
    await handler.Requested.Task.WaitAsync(Token);
    await model.CheckAudienceAsync(Token);
    Assert.False(await model.ShareAsync(Token));
    session.Current = session.Current with { NativeSessionEpoch = session.Current.NativeSessionEpoch + 1 };
    handler.Release.SetResult();
    await pending;
    Assert.Null(model.ProfileAudience);
    Assert.False(model.CanShare);
    Assert.False(model.IsCheckingAudience);
  }
}
