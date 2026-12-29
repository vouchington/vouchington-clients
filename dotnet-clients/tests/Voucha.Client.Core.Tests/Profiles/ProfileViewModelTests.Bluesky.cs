using System.Text.Json;
using Voucha.Client.Core.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Profiles;

public sealed partial class ProfileViewModelTests
{
  [Theory]
  [InlineData("alice.example")]
  [InlineData(" @alice.example ")]
  public async Task PublicProfileShowsOnlyTheReturnedBlueskyHandle(string handle)
  {
    var token = TestContext.Current.CancellationToken;
    var settings = new RecordingSettingsService
    {
      ProfileResponse = JsonSerializer.Deserialize<UserResponse>($$$"""
          {"user":{"id":"user-1","username":"alice"},"bluesky_account":{"did":"did:plc:example","handle":"{{{handle}}}"}}
          """, VouchaApiJson.Options),
    };
    using var model = NewViewModel(settings, new RecordingPostsService());
    await model.LoadPublicAsync("alice", cancellationToken: token);
    Assert.True(model.HasBlueskyHandle);
    Assert.Equal("@alice.example", model.BlueskyHandle);

    settings.ProfileResponse = JsonSerializer.Deserialize<UserResponse>("""
        {"user":{"id":"user-1","username":"alice"},"bluesky_account":{"did":"did:plc:example","handle":"  "}}
        """, VouchaApiJson.Options);
    await model.LoadPublicAsync("alice", cancellationToken: token);
    Assert.False(model.HasBlueskyHandle);
    Assert.Null(model.BlueskyHandle);

    settings.ProfileResponse = JsonSerializer.Deserialize<UserResponse>("""
        {"user":{"id":"user-3","username":"carol"}}
        """, VouchaApiJson.Options);
    await model.LoadPublicAsync("carol", cancellationToken: token);
    Assert.False(model.HasBlueskyHandle);
    Assert.Null(model.BlueskyHandle);
  }
}
