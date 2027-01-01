using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.NewsFeeds;

public sealed partial class RssFeedItemDetailViewModel
{
  private readonly ISessionStore? sessionStore;
  private SessionSnapshot? readViewer;
  private bool updatingRead;

  public bool CanChangeRead => service is INewsReadService &&
      Detail?.Item is { IsArticle: true, IsHidden: false } item &&
      string.Equals(item.Id, itemId, StringComparison.OrdinalIgnoreCase) &&
      readViewer?.Identity is { SuspendedAt: null } &&
      sessionStore?.Current.Identity is { SuspendedAt: null } &&
      readViewer.MemberBinding == sessionStore.Current.MemberBinding;

  public bool ReadActionEnabled => CanChangeRead && !updatingRead;
  public string ReadActionLabel => Detail?.Item.IsRead == true
      ? localization.Localize(UiMessageKey.SharedReadBookmarkMarkUnread)
      : localization.Localize(UiMessageKey.NativeDotnetDynamicMarkRead);

  public Task EnsureViewerAsync(CancellationToken cancellationToken = default)
  {
    if (readViewer?.MemberBinding != sessionStore?.Current.MemberBinding)
    {
      // A cold-start anonymous request can be replaced by the startup identity. Never
      // transfer an already authenticated reader's open action to another session.
      if (readViewer?.Identity is not null) readHandled = true;
      Deactivate();
      Detail = null;
    }
    return HasDetail ? Task.CompletedTask : LoadAsync(cancellationToken);
  }

  public void NotifyReadState()
  {
    OnPropertyChanged(nameof(CanChangeRead));
    OnPropertyChanged(nameof(ReadActionEnabled));
    OnPropertyChanged(nameof(ReadActionLabel));
  }

  public async Task ChangeReadAsync(CancellationToken cancellationToken = default)
  {
    if (!ReadActionEnabled || service is not INewsReadService reads || Detail is not { } current) return;
    var version = loadVersion;
    var epoch = readViewer!.NativeSessionEpoch;
    updatingRead = true;
    OnPropertyChanged(nameof(ReadActionEnabled));
    ErrorMessage = null;
    try
    {
      await reads.SetReadForSessionAsync(current.Item.Id, !current.Item.IsRead, epoch, cancellationToken).ConfigureAwait(true);
      if (version == loadVersion && CanChangeRead)
        Detail = current with { Item = current.Item with { IsRead = !current.Item.IsRead } };
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    catch (Exception ex) when (ex is HttpRequestException or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException or OperationCanceledException)
    {
      if (version == loadVersion && CanChangeRead) ErrorMessage = localization.Localize(UiMessageKey.NativeDotnetCsharpActionFailed);
    }
    finally
    {
      if (version == loadVersion)
      {
        updatingRead = false;
        NotifyReadState();
      }
    }
  }
}
