using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Auth;

namespace Voucha.Client.Core.Search;

public sealed partial class OmnisearchViewModel
{
  private void OnViewerChanged(object? sender, NavigationViewerChangedEventArgs args) => DispatchViewerStateChanged();

  private void OnSessionChanged(object? sender, SessionChangedEventArgs args) => DispatchViewerStateChanged();

  private void DispatchViewerStateChanged()
  {
    if (syncContext is not null && syncContext != SynchronizationContext.Current)
    {
      syncContext.Post(_ => NotifyViewerStateChanged(), null);
    }
    else
    {
      NotifyViewerStateChanged();
    }
  }

  private void NotifyViewerStateChanged()
  {
    OnPropertyChanged(nameof(CanSearchPeople));
    if (SupportsWebSearchNavigation && ActiveSurface == OmnisearchWebSearchSurface.Search)
    {
      SelectGroup(null);
      ResetWebPage();
      ++searchRequestId;
      activeSearchCancellation?.Cancel();
      remapGroups = null;
      Groups = [];
      IsLoading = false;
      ErrorMessage = null;
    }
    OnPropertyChanged(nameof(CanVoteSelectedHostname));
    OnPropertyChanged(nameof(CanClearSelectedHostnameVote));
    OnPropertyChanged(nameof(CanUseSelectedHostnameActions));
    OnPropertyChanged(nameof(CanTriggerSelectedUrlCrawl));
    OnPropertyChanged(nameof(HasSelectedReportTarget));
    OnPropertyChanged(nameof(CanReportSelectedHostname));
  }
}
