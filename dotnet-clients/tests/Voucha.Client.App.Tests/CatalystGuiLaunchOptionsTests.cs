using Voucha.Client.App;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed class CatalystGuiLaunchOptionsTests
{
  [Fact]
  public void OrdinaryLaunchDoesNotActivateFixturesOrChangeRootNavigation()
  {
    var options = CatalystGuiLaunchOptions.FromArguments(["Voucha", "unrelated"]);
    Assert.False(options.IsActive);
  }

  [Fact]
  public void RootShellLaunchActivatesFixtures()
  {
    var options = CatalystGuiLaunchOptions.FromArguments(["Voucha", "--ui-testing-root-shell-smoke"]);
    Assert.True(options.IsActive);
  }

  [Fact]
  public void NullArgumentListFailsClosed() =>
      Assert.Throws<ArgumentNullException>(() => CatalystGuiLaunchOptions.FromArguments(null!));
}
