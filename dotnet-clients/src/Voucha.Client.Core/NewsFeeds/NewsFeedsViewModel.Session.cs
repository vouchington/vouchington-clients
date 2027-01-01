namespace Voucha.Client.Core.NewsFeeds;

public sealed partial class NewsFeedsViewModel
{
  public async Task ReloadAfterSessionChangedAsync(
      bool isAuthenticated,
      CancellationToken cancellationToken = default)
  {
    if (newsFeedService is INewsFeedSessionState sessionState)
    {
      sessionState.ResetSessionState();
    }

    if (!isAuthenticated)
    {
      UseViewer(null);
      SelectedScope = SelectedScope.GetSignedOutScope();
    }

    await LoadAsync(cancellationToken).ConfigureAwait(true);
  }
}
