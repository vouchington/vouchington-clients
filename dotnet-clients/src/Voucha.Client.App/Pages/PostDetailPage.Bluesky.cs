using System.ComponentModel;
using Voucha.Client.Core.Fediverse;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

public partial class PostDetailPage
{
  private INavigationViewerProvider? blueskyViewers;
  private INativeExternalBrowser? blueskyBrowser;
  private Uri? blueskyWeb;
  private PostDetailPageBinding? blueskyBinding;

  internal void AttachBluesky(INavigationViewerProvider viewers, INativeExternalBrowser browser, Uri web)
  {
    DetachBluesky();
    if (BindingContext is not PostDetailPageBinding detail) return;
    blueskyBinding = detail;
    blueskyViewers = viewers;
    blueskyBrowser = browser;
    blueskyWeb = web;
    viewers.ViewerChanged += OnSharingViewerChanged;
    detail.PropertyChanged += OnSharingPostChanged;
    RefreshBluesky();
  }

  internal void DetachBluesky()
  {
    if (blueskyViewers is not null) blueskyViewers.ViewerChanged -= OnSharingViewerChanged;
    if (blueskyBinding is not null) blueskyBinding.PropertyChanged -= OnSharingPostChanged;
    blueskyViewers = null;
    blueskyBrowser = null;
    blueskyBinding = null;
    ShareBluesky.IsVisible = false;
    ShareBlueskyError.IsVisible = false;
  }

  private void OnSharingViewerChanged(object? sender, NavigationViewerChangedEventArgs args) =>
      Dispatcher.Dispatch(RefreshBluesky);

  private void OnSharingPostChanged(object? sender, PropertyChangedEventArgs args)
  {
    if (args.PropertyName is nameof(PostDetailPageBinding.HasRoot) or nameof(PostDetailPageBinding.CanCompose))
      RefreshBluesky();
  }

  private Uri? Composer()
  {
    if (blueskyBinding is not { CanCompose: true, RootRow: { } row, IsLoading: false, HasError: false } detail ||
        BindingContext != detail || blueskyViewers?.CurrentViewer is not { IdentityId: { } id } viewer ||
        detail.CurrentUserId != id || blueskyWeb is null) return null;
    return BlueskyPostShare.Compose(row.Post, detail.ViewModel.CommunityReviewState, viewer, blueskyWeb);
  }

  private void RefreshBluesky()
  {
    ShareBluesky.IsVisible = Composer() is not null;
    ShareBlueskyError.IsVisible = false;
  }

  private async void OnShareBlueskyClicked(object? sender, EventArgs args)
  {
    if (blueskyBrowser is not { } browser || !ShareBluesky.IsEnabled || Composer() is not { } uri) return;
    ShareBluesky.IsEnabled = false;
    var opened = false;
    await PageLoadGuard.RunAsync(async () => { opened = await browser.OpenAsync(uri).ConfigureAwait(true); });
    ShareBluesky.IsEnabled = true;
    ShareBlueskyError.IsVisible = !opened && Composer() == uri;
  }
}
