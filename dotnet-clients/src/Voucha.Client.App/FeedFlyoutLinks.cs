using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Navigation;

namespace Voucha.Client.App;

internal sealed class FeedFlyoutLinks
{
  private readonly List<(MenuItem Menu, UiMessageKey Label)> links = [];

  internal IEnumerable<MenuItem> Items => links.Select(link => link.Menu);

  // Called as part of the shell rebuild, after the old viewer's items have been cleared.
  internal void AddTo(AppShell shell, TabBar tabs, NavigationViewer viewer, IUiLocalization localization)
  {
    links.Clear();
    if (!viewer.IsAuthenticated) return;

    Shell.SetFlyoutBehavior(tabs, FlyoutBehavior.Flyout);
    foreach (var item in NavigationCatalog.GetVisibleBottomTabs(viewer)
                 .SelectMany(intent => NavigationCatalog.GetVisibleGroups(intent, viewer))
                 .SelectMany(group => NavigationCatalog.GetVisibleItems(group, viewer)))
    {
      if (item.Href is not ("/feed/posts" or "/feed/news" or "/feed/podcasts" or "/feed/videos" or "/feed/referral-links"))
        continue;
      var menu = new MenuItem
      {
        AutomationId = item.DataPw,
        Text = localization.Localize(item.LabelKey),
        Command = new Command(() =>
        {
          shell.FlyoutIsPresented = false;
          _ = shell.OpenNativePathAsync(item.Href);
        }),
      };
      links.Add((menu, item.LabelKey));
      shell.Items.Add(menu);
    }
  }

  internal void RefreshLabels(IUiLocalization localization)
  {
    foreach (var (menu, label) in links) menu.Text = localization.Localize(label);
  }
}
