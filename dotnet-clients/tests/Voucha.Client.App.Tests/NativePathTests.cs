using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class NativePathTests
{
  [Theory]
  [InlineData("file:///discussion/slug/comment/123")]
  [InlineData("//example.test/discussion")]
  [InlineData(@"/\example.test/discussion")]
  [InlineData("javascript:alert(1)")]
  [InlineData("https://example.test/discussion")]
  public async Task UnsupportedTargetsNeverReachTheAppLinkHandler(string path)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var shell = new AppShell();
    await shell.OpenNativePathAsync(path);
    Assert.Null(shell.LastAppLink);
  }

  [Theory]
  [InlineData("/discussion/slug/comment/123?view=full")]
  [InlineData("discussion/slug/comment/123?view=full")]
  [InlineData("voucha://discussion/slug/comment/123?view=full")]
  public async Task ServerRelativeAndNativeUrlsPreserveTheCommentAndQuery(string path)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var shell = new AppShell();
    await shell.OpenNativePathAsync(path);
    Assert.Equal("/discussion/slug/comment/123?view=full", shell.LastOpenedPath);
  }
}
