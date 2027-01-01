using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.NewsFeeds;

public sealed partial class NewsFeedsViewModel
{
  public bool IsUnreadOnly { get; private set; }

  public bool CanFilterUnread => !string.IsNullOrWhiteSpace(viewerId) && !SelectedScope.IsSourcesScope();

  public string UnreadOnlyLabel => localization.Localize(UiMessageKey.SharedReadBookmarkUnreadOnly);

  public Task SetUnreadOnlyAsync(bool selected, CancellationToken cancellationToken = default)
  {
    if (!CanFilterUnread || IsUnreadOnly == selected) return Task.CompletedTask;
    ClearRows();
    IsUnreadOnly = selected;
    OnPropertyChanged(nameof(IsUnreadOnly));
    return LoadAsync(cancellationToken);
  }
}
