using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Navigation;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class FeedFlyoutLinksTests
{
  [Fact]
  public void SignedInFlyoutOpensEachFeedAndDropsLinksOnSignOut()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application();
    var shell = new AppShell();
    var tabs = new TabBar();
    shell.Items.Add(tabs);
    var links = new FeedFlyoutLinks();
    links.AddTo(shell, tabs, new NavigationViewer(true, []), UiLocalization.English);

    var routes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
      ["Posts Feed"] = "/feed/posts",
      ["News Feed"] = "/feed/news",
      ["Podcast Episodes Feed"] = "/feed/podcasts",
      ["Video Feed"] = "/feed/videos",
      ["Referral Links Feed"] = "/feed/referral-links",
    };
    Assert.Equal(FlyoutBehavior.Flyout, Shell.GetFlyoutBehavior(tabs));
    Assert.Equal(routes.Count + 1, shell.Items.Count);
    foreach (var menu in links.Items)
    {
      Assert.True(routes.Remove(menu.Text, out var path));
      menu.Command.Execute(null);
      Assert.Equal(path, shell.LastOpenedPath);
    }
    Assert.Empty(routes);

    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("fr"));
    links.RefreshLabels(new UiLocalization(locale));
    Assert.DoesNotContain(links.Items, menu => menu.Text == "News Feed");

    shell.Items.Clear();
    links.AddTo(shell, new TabBar(), NavigationViewer.Anonymous, UiLocalization.English);
    Assert.Empty(links.Items);
    Assert.Empty(shell.Items);
  }
}
