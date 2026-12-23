using System.Runtime.CompilerServices;
using Voucha.Client.Core.Auth;

namespace Voucha.Client.App.Controls;

/// <summary>
/// Puts the staff two-factor banner above every page of the app shell. A page is only re-templated
/// once the banner is needed, so everyone else's pages are left alone.
/// </summary>
internal static class StaffMfaBannerHost
{
  private static readonly ConditionalWeakTable<ContentPage, StaffMfaBannerView> Banners = [];

  public static void Attach(Page page, ISessionStore sessionStore, Func<string, Task> openPathAsync)
  {
    // Modal pages are dialogs, not shell pages.
    if (page is not ContentPage { ControlTemplate: null } contentPage ||
        page.Navigation.ModalStack.Contains(page) ||
        Banners.TryGetValue(contentPage, out _))
      return;

    var banner = new StaffMfaBannerView(sessionStore, openPathAsync);
    Banners.Add(contentPage, banner);
    contentPage.Appearing += (_, _) => banner.Attach();
    contentPage.Disappearing += (_, _) => banner.Detach();
    banner.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == VisualElement.IsVisibleProperty.PropertyName) ShowAbove(contentPage, banner);
    };
    ShowAbove(contentPage, banner);
  }

  private static void ShowAbove(ContentPage page, StaffMfaBannerView banner)
  {
    if (!banner.IsVisible || page.ControlTemplate is not null) return;

    page.ControlTemplate = new ControlTemplate(() =>
    {
      var layout = new Grid
      {
        RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
      };
      layout.Add(banner);
      layout.Add(new ContentPresenter(), row: 1);
      return layout;
    });
    // Applying a template drops the content's inherited binding context, so hand it back.
    if (page.Content is { } content) BindableObject.SetInheritedBindingContext(content, page.BindingContext);
  }
}
