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
      ResponseUser = new User("user-1", "alice", BlueskyAccount: new BlueskyAccount("did:plc:example", handle)),
    };
    using var model = NewViewModel(settings, new RecordingPostsService());
    await model.LoadPublicAsync("alice", cancellationToken: token);
    Assert.True(model.HasBlueskyHandle);
    Assert.Equal("@alice.example", model.BlueskyHandle);

    settings.ResponseUser = new User("user-2", "bob", BlueskyAccount: new BlueskyAccount("did:plc:other", "  "));
    await model.LoadPublicAsync("bob", cancellationToken: token);
    Assert.False(model.HasBlueskyHandle);
    Assert.Null(model.BlueskyHandle);

    settings.ResponseUser = new User("user-3", "carol");
    await model.LoadPublicAsync("carol", cancellationToken: token);
    Assert.False(model.HasBlueskyHandle);
    Assert.Null(model.BlueskyHandle);
  }
}
