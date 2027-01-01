using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.NewsFeeds;

public sealed partial class RssFeedItemDetailViewModel
{
  private readonly ISessionStore? sessionStore;
  private SessionSnapshot? readViewer;
  private sealed class ReadAttempt(bool target)
  {
    public bool Target { get; } = target;
    public NewsReadFailure Failure { get; set; }
    public bool? Succeeded { get; set; }
  }

  private ReadAttempt? pendingRead;
  private ReadAttempt? coveredFailure;
  private bool retryRead;

  public bool CanChangeRead => service is INewsReadService &&
      Detail?.Item is { IsArticle: true, IsHidden: false } item &&
      string.Equals(item.Id, itemId, StringComparison.OrdinalIgnoreCase) &&
      readViewer?.Identity is { SuspendedAt: null } &&
      sessionStore?.Current.Identity is { SuspendedAt: null } &&
      readViewer.MemberBinding == sessionStore.Current.MemberBinding;

  public bool ReadActionEnabled => CanChangeRead && pendingRead is null;
  public string ReadActionLabel => Detail?.Item.IsRead == true
      ? localization.Localize(UiMessageKey.SharedReadBookmarkMarkUnread)
      : localization.Localize(UiMessageKey.NativeDotnetDynamicMarkRead);

  public Task EnsureViewerAsync(CancellationToken cancellationToken = default)
  {
    ResetChangedViewer();
    return HasDetail ? Task.CompletedTask : LoadAsync(cancellationToken);
  }

  private void ResetChangedViewer()
  {
    if (readViewer?.MemberBinding != sessionStore?.Current.MemberBinding)
    {
      // A cold-start anonymous request can be replaced by the startup identity. Never
      // transfer an already authenticated reader's open action to another session.
      if (readViewer?.Identity is not null) readHandled = true;
      Deactivate();
      pendingRead = null;
      coveredFailure = null;
      readViewer = null;
      retryRead = false;
      Detail = null;
    }
  }

  public void NotifyReadState()
  {
    OnPropertyChanged(nameof(CanChangeRead));
    OnPropertyChanged(nameof(ReadActionEnabled));
    OnPropertyChanged(nameof(ReadActionLabel));
  }

  public Task RetryAsync(CancellationToken cancellationToken = default)
  {
    if (readViewer?.MemberBinding != sessionStore?.Current.MemberBinding) return EnsureViewerAsync(cancellationToken);
    return retryRead ? ChangeReadAsync(cancellationToken) : LoadAsync(cancellationToken);
  }

  public async Task ChangeReadAsync(CancellationToken cancellationToken = default)
  {
    if (!ReadActionEnabled || service is not INewsReadService reads || Detail is not { } current) return;
    var epoch = readViewer!.NativeSessionEpoch;
    var attempt = new ReadAttempt(!current.Item.IsRead);
    pendingRead = attempt;
    retryRead = false;
    OnPropertyChanged(nameof(ReadActionEnabled));
    ErrorMessage = null;
    try
    {
      await reads.SetReadForSessionAsync(current.Item.Id, attempt.Target, epoch, cancellationToken).ConfigureAwait(true);
      attempt.Succeeded = true;
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
    catch (Exception ex) when (ex is HttpRequestException or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException or OperationCanceledException)
    {
      // A reappearing page can finish reloading before or after this write.
      attempt.Failure = NewsReadFailure.From(ex);
      attempt.Succeeded = false;
    }
    finally
    {
      if (pendingRead == attempt)
      {
        // While covered there is no article to reconcile. Wait for a fresh server
        // state before deciding whether the reader still needs the failed action.
        if (!HasDetail && attempt.Succeeded == false) coveredFailure = attempt;
        else if (attempt.Succeeded is not null) ReconcileRead(attempt);
        pendingRead = null;
        NotifyReadState();
      }
    }
  }

  private void ReconcileRead(ReadAttempt attempt)
  {
    if (!CanChangeRead || Detail is not { } current || current.Item.IsRead == attempt.Target) return;
    if (attempt.Succeeded == true)
      Detail = current with { Item = current.Item with { IsRead = attempt.Target } };
    else
    {
      retryRead = true;
      ErrorMessage = attempt.Failure.Message(localization);
    }
  }
}
