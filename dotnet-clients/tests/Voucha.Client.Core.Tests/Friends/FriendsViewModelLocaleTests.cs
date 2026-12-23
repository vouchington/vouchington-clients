using Voucha.Client.Core.Api;
using Voucha.Client.Core.Friends;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Friends;

public sealed partial class FriendsViewModelTests
{
  [Fact]
  public async Task AShownDeletedUserNameFollowsALocaleChange()
  {
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var service = new RecordingFriendsService(
        following: CreateFollowingResponse(new User("friend-1", null!, null)),
        followers: CreateFollowersResponse());
    var viewModel = new FriendsViewModel(service, "user-abc", localization: new UiLocalization(controller));
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    var shown = viewModel.Items;
    Assert.Equal("Deleted user", Assert.Single(shown).PrimaryLabel);

    controller.ApplySavedLocale("es");
    viewModel.OnUiLocaleChanged();

    Assert.Equal("Usuario eliminado", Assert.Single(viewModel.Items).PrimaryLabel);
    // A new list makes the bound rows read their names again.
    Assert.NotSame(shown, viewModel.Items);
  }
}
